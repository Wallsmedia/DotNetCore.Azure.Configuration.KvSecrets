using Azure;
using Azure.Security.KeyVault.Secrets;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AspNetCore.Azure.Configuration.KvSecrets
{
    /// <summary>
    /// An Azure Key Vault secrets <see cref="ConfigurationProvider"/>.
    /// Loads the configured secrets (or all enabled secrets) in parallel and, when
    /// <see cref="AzureKvConfigurationOptions.ReloadInterval"/> is set, polls the Key Vault for changes.
    /// </summary>
    public class AzureKvConfigurationProvider : ConfigurationProvider, IDisposable
    {
        private readonly TimeSpan? _reloadInterval;
        private Task _pollingTask;

        private readonly SecretClient _client;
        private List<string> _uploadKeyList;
        private Dictionary<string, string> _uploadAndMapKeys;
        private KeyVaultSecretNameEncoder _keyVaultSecretNameEncoder;
        private string _configurationSectionPrefix;
        private Dictionary<string, LoadedSecret> _loadedSecrets;

        private bool _fullLoad;
        private readonly CancellationTokenSource _cancellationToken;
        private readonly AzureKvConfigurationOptions _options;

        /// <summary>
        /// Initializes a new instance of the <see cref="AzureKvConfigurationProvider"/> class that uses an existing <see cref="SecretClient"/>.
        /// </summary>
        /// <param name="secretClient">The <see cref="SecretClient"/> used to read secrets from the Key Vault.</param>
        /// <param name="options">The <see cref="AzureKvConfigurationOptions"/> that control which secrets are loaded and how.</param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/> or its <see cref="AzureKvConfigurationOptions.KeyVaultSecretNameEncoder"/> is <see langword="null"/>.</exception>
        public AzureKvConfigurationProvider(SecretClient secretClient, AzureKvConfigurationOptions options)
        {
            Argument.AssertNotNull(options, nameof(options));
            Argument.AssertNotNull(options.KeyVaultSecretNameEncoder, nameof(options.KeyVaultSecretNameEncoder));

            _reloadInterval = options.ReloadInterval;
            _client = secretClient;
            _uploadKeyList = options.VaultSecrets != null ? new List<string>(options.VaultSecrets) : new List<string>();
            _uploadAndMapKeys = options.VaultSecretMap != null ? new Dictionary<string, string>(options.VaultSecretMap) : new Dictionary<string, string>();
            _configurationSectionPrefix = options.ConfigurationSectionPrefix;
            _keyVaultSecretNameEncoder = options.KeyVaultSecretNameEncoder;

            _fullLoad = _uploadKeyList.Count == 0 && _uploadAndMapKeys.Count == 0;
            _cancellationToken = new CancellationTokenSource();
            _options = options;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="AzureKvConfigurationProvider"/> class.
        /// A <see cref="SecretClient"/> is created from <see cref="AzureKvConfigurationOptions.VaultUri"/> and <see cref="AzureKvConfigurationOptions.Credential"/>.
        /// </summary>
        /// <param name="options">The <see cref="AzureKvConfigurationOptions"/> that control which secrets are loaded and how.</param>
        /// <exception cref="ArgumentNullException"><paramref name="options"/>, or its Credential, VaultUri or
        /// <see cref="AzureKvConfigurationOptions.KeyVaultSecretNameEncoder"/>, is <see langword="null"/>.</exception>
        public AzureKvConfigurationProvider(AzureKvConfigurationOptions options)
        {
            Argument.AssertNotNull(options, nameof(options));
            Argument.AssertNotNull(options.Credential, nameof(options.Credential));
            Argument.AssertNotNull(options.VaultUri, nameof(options.VaultUri));
            Argument.AssertNotNull(options.KeyVaultSecretNameEncoder, nameof(options.KeyVaultSecretNameEncoder));

            _reloadInterval = options.ReloadInterval;
            _client = new SecretClient(options.VaultUri, options.Credential);
            _uploadKeyList = options.VaultSecrets != null ? new List<string>(options.VaultSecrets) : new List<string>();
            _uploadAndMapKeys = options.VaultSecretMap != null ? new Dictionary<string, string>(options.VaultSecretMap) : new Dictionary<string, string>();
            _configurationSectionPrefix = options.ConfigurationSectionPrefix;
            _keyVaultSecretNameEncoder = options.KeyVaultSecretNameEncoder;

            _fullLoad = _uploadKeyList.Count == 0 && _uploadAndMapKeys.Count == 0;
            _cancellationToken = new CancellationTokenSource();
            _options = options;
        }

        #region IConfigurationProvider
        /// <summary>
        /// Loads the secrets from the Key Vault into this provider.
        /// A failed load is retried every <see cref="AzureKvConfigurationOptions.AzureErrorReloadDelay"/> seconds,
        /// up to <see cref="AzureKvConfigurationOptions.AzureErrorReloadTimes"/> times, before the exception is rethrown.
        /// </summary>
        public override void Load()
        {
            bool loaded = false;
            int tolerance = _options.AzureErrorReloadTimes;
            do
            {

                try
                {
                    LoadAsync().GetAwaiter().GetResult();
                    loaded = true;

                }
                catch (Exception /*ex*/)
                {
                    Thread.Sleep(TimeSpan.FromSeconds(_options.AzureErrorReloadDelay));
                    loaded = false;
                    if (tolerance-- <= 0)
                    {
                        throw;
                    }
                }

            } while (!loaded);
        }

        #endregion

        private async Task PollForSecretChangesAsync()
        {
            while (!_cancellationToken.IsCancellationRequested)
            {
                await WaitForReload().ConfigureAwait(false);
                try
                {
                    await LoadAsync().ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // Ignore
                }
            }
        }

        /// <summary>
        /// Waits for <see cref="AzureKvConfigurationOptions.ReloadInterval"/> to elapse before the next reload.
        /// It is called only when a reload interval is configured, and it ends early when the provider is disposed.
        /// </summary>
        /// <returns>A task that completes when the next reload is due.</returns>
        protected virtual Task WaitForReload()
        {
            // WaitForReload is only called when the _reloadInterval has a value.
            return Task.Delay(_reloadInterval.Value, _cancellationToken.Token);
        }

        private async Task LoadAsync()
        {
            using var secretLoader = new ParallelSecretLoader(_client, skipMissingSecrets: true);
            var newLoadedSecrets = new Dictionary<string, LoadedSecret>();
            var previousLoadedSecrets = Volatile.Read(ref _loadedSecrets);
            // Work on a copy so a failed load leaves the previously loaded secrets intact.
            var oldLoadedSecrets = previousLoadedSecrets != null
                ? new Dictionary<string, LoadedSecret>(previousLoadedSecrets)
                : null;

            try
            {
                await QueueSecretsToLoadAsync(secretLoader, newLoadedSecrets, oldLoadedSecrets).ConfigureAwait(false);
            }
            catch
            {
                // Let the already started requests finish before the loader is disposed, and observe their exceptions.
                try
                {
                    await secretLoader.WaitForAllSecrets().ConfigureAwait(false);
                }
                catch
                {
                    // Ignore, the original exception is rethrown.
                }
                throw;
            }

            // Secrets deleted between listing and reading come back as null and are skipped.
            var loadedSecrets = (await secretLoader.WaitForAllSecrets().ConfigureAwait(false))
                .Where(s => s != null)
                .ToArray();

            foreach (var secretBundle in loadedSecrets)
            {
                string configName = secretBundle.Value.Name;

                if (!_fullLoad)
                {
                    if (_uploadAndMapKeys.Keys.Contains(configName))
                    {
                        configName = _uploadAndMapKeys[configName];
                    }
                }

                if (!string.IsNullOrWhiteSpace(_configurationSectionPrefix))
                {
                    configName = _configurationSectionPrefix + ConfigurationPath.KeyDelimiter + configName;
                }

                newLoadedSecrets[secretBundle.Value.Name] = new LoadedSecret(_keyVaultSecretNameEncoder(configName),
                    secretBundle.Value.Value, secretBundle.Value.Properties.UpdatedOn);
            }

            _loadedSecrets = newLoadedSecrets;

            // Reload is needed if we are loading secrets that were not loaded before or
            // secret that was loaded previously is not available anymore
            if (loadedSecrets.Any() || oldLoadedSecrets?.Any() == true)
            {
                SetData(_loadedSecrets, fireToken: previousLoadedSecrets != null);
            }

            // schedule a polling task only if none exists and a valid delay is specified
            if (_pollingTask == null && _reloadInterval != null)
            {
                _pollingTask = PollForSecretChangesAsync();
            }
        }

        private async Task QueueSecretsToLoadAsync(ParallelSecretLoader secretLoader, Dictionary<string, LoadedSecret> newLoadedSecrets, Dictionary<string, LoadedSecret> oldLoadedSecrets)
        {
            if (_fullLoad)
            {
                AsyncPageable<SecretProperties> secretPages = _client.GetPropertiesOfSecretsAsync();
                await foreach (var secret in secretPages.ConfigureAwait(false))
                {
                    if (secret.Enabled != true)
                    {
                        continue;
                    }
                    VerifySecretToload(secretLoader, newLoadedSecrets, oldLoadedSecrets, secret);
                }
            }
            else
            {
                foreach (var key in _uploadKeyList)
                {
                    AsyncPageable<SecretProperties> secretProperties = _client.GetPropertiesOfSecretVersionsAsync(key);
                    var secretList = await secretProperties.ToListAsync().ConfigureAwait(false);
                    var secret = secretList.OrderByDescending(s => s.UpdatedOn).FirstOrDefault(w => w.Enabled.GetValueOrDefault());
                    if (secret != null)
                    {
                        VerifySecretToload(secretLoader, newLoadedSecrets, oldLoadedSecrets, secret);
                    }
                }

                foreach (var keyValue in _uploadAndMapKeys)
                {
                    AsyncPageable<SecretProperties> secretProperties = _client.GetPropertiesOfSecretVersionsAsync(keyValue.Key);
                    var secretList = await secretProperties.ToListAsync().ConfigureAwait(false);
                    var secret = secretList.OrderByDescending(s => s.UpdatedOn).FirstOrDefault(w => w.Enabled.GetValueOrDefault());
                    if (secret != null)
                    {
                        VerifySecretToload(secretLoader, newLoadedSecrets, oldLoadedSecrets, secret);
                    }
                }
            }
        }

        private static void VerifySecretToload(ParallelSecretLoader secretLoader, Dictionary<string, LoadedSecret> newLoadedSecrets, Dictionary<string, LoadedSecret> oldLoadedSecrets, SecretProperties secret)
        {
            var secretId = secret.Name;
            if (oldLoadedSecrets != null &&
                oldLoadedSecrets.TryGetValue(secretId, out var existingSecret) &&
                existingSecret.IsUpToDate(secret.UpdatedOn))
            {
                oldLoadedSecrets.Remove(secretId);
                newLoadedSecrets.Add(secretId, existingSecret);
            }
            else
            {
                secretLoader.AddSecretToLoad(secret.Name);
            }
        }

        private void SetData(Dictionary<string, LoadedSecret> loadedSecrets, bool fireToken)
        {
            var data = new Dictionary<string, string>(loadedSecrets.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var secretItem in loadedSecrets)
            {
                data.Add(secretItem.Value.Key, secretItem.Value.Value);
            }

            Data = data;
            if (fireToken)
            {
                OnReload();
            }
        }

        /// <summary>
        /// Stops the background polling for secret changes and releases the provider's resources.
        /// </summary>
        public void Dispose()
        {
            _cancellationToken.Cancel();
            _cancellationToken.Dispose();
        }

        private readonly struct LoadedSecret
        {
            public LoadedSecret(string key, string value, DateTimeOffset? updated)
            {
                Key = key;
                Value = value;
                Updated = updated;
            }

            public string Key { get; }
            public string Value { get; }
            public DateTimeOffset? Updated { get; }

            public bool IsUpToDate(DateTimeOffset? updated)
            {
                if (updated.HasValue != Updated.HasValue)
                {
                    return false;
                }

                return updated.GetValueOrDefault() == Updated.GetValueOrDefault();
            }
        }
    }
}
