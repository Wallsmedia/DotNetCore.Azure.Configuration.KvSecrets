using Azure.Core;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;

namespace AspNetCore.Azure.Configuration.KvSecrets;

/// <summary>
/// Converts an Azure Key Vault secret name into a configuration key.
/// </summary>
/// <param name="secretName">The secret name, including any configuration section prefix.</param>
/// <returns>The configuration key to store the secret value under.</returns>
public delegate string KeyVaultSecretNameEncoder(string secretName);

/// <summary>
/// Options that control how <see cref="AzureKvConfigurationExtensions"/> loads secrets from Azure Key Vault.
/// </summary>
public class AzureKvConfigurationOptions
{
    /// <summary>
    /// The default value of <see cref="ConfigurationSectionPrefix"/>.
    /// </summary>
    public const string ConfigurationSectionPrefixDefault = "secrets";

    /// <summary>
    /// Creates a new instance of <see cref="AzureKvConfigurationOptions"/>.
    /// </summary>
    public AzureKvConfigurationOptions()
    {
    }

    /// <summary>
    /// Gets or sets the URI of the Azure Key Vault, for example <c>https://myvault.vault.azure.net/</c>.
    /// </summary>
    public Uri VaultUri { get; set; }

    /// <summary>
    /// Gets or sets the <see cref="TokenCredential"/> used to authenticate with the Key Vault.
    /// </summary>
    public TokenCredential Credential { get; set; }

    /// <summary>
    /// Gets or sets the names of the secrets to load from the Key Vault.
    /// If both this list and <see cref="VaultSecretMap"/> are empty, all enabled secrets are loaded.
    /// </summary>
    public List<string> VaultSecrets { get; set; } = new List<string>();

    /// <summary>
    /// Gets or sets the secrets to load from the Key Vault and rename.
    /// The key is the secret name in the Key Vault; the value is the configuration name to use instead.
    /// </summary>
    public Dictionary<string, string> VaultSecretMap { get; set; } = new Dictionary<string, string>();

    /// <summary>
    /// Gets or sets the delegate that converts a secret name into a configuration key.
    /// The default implementation replaces <c>--</c> with the configuration key delimiter (<c>:</c>),
    /// because Key Vault secret names cannot contain <c>:</c>.
    /// </summary>
    public KeyVaultSecretNameEncoder KeyVaultSecretNameEncoder { get; set; } = KeyVaultSecretNameEncoderDefault;

    /// <summary>
    /// Gets or sets the configuration section prefix prepended to every loaded key.
    /// The default is <see cref="ConfigurationSectionPrefixDefault"/>; set it to <see langword="null"/> or empty to disable the prefix.
    /// </summary>
    public string ConfigurationSectionPrefix { get; set; } = ConfigurationSectionPrefixDefault;

    /// <summary>
    /// Gets or sets the interval between polls of the Key Vault for changed secrets.
    /// <see langword="null"/> (the default) disables reloading.
    /// </summary>
    public TimeSpan? ReloadInterval { get; set; }

    static string KeyVaultSecretNameEncoderDefault(string secretName)
    {
        return secretName.Replace("--", ConfigurationPath.KeyDelimiter);
    }

    /// <summary>
    /// Gets or sets how many times a failed initial load is retried before the exception is rethrown. The default is 12.
    /// </summary>
    public int AzureErrorReloadTimes { get; set; } = 12;

    /// <summary>
    /// Gets or sets the delay, in seconds, between retries of a failed initial load. The default is 5.
    /// </summary>
    public int AzureErrorReloadDelay { get; set; } = 5;
}
