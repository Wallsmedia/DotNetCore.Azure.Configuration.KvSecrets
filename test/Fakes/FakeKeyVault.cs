using Azure;
using Azure.Security.KeyVault.Secrets;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace AspNetCore.Azure.Configuration.KvSecrets.Tests;

/// <summary>
/// An in-memory Azure Key Vault. It exposes a mocked <see cref="SecretClient"/> whose behaviour is driven by the
/// current content of the vault, so tests can change the vault between loads without re-arranging mocks.
/// No network access is ever made.
/// </summary>
public sealed class FakeKeyVault
{
    private static readonly Uri VaultUri = new Uri("https://fake.vault.azure.net/");

    private readonly object _gate = new object();
    private readonly Dictionary<string, List<KeyVaultSecret>> _secrets = new Dictionary<string, List<KeyVaultSecret>>(StringComparer.Ordinal);
    private readonly List<string> _requestedSecrets = new List<string>();
    private readonly Mock<SecretClient> _mock = new Mock<SecretClient>();

    private int _pendingFailures;
    private Exception _failure;
    private int _currentGets;
    private int _maxConcurrentGets;
    private int _listCalls;
    private int _listVersionsCalls;
    private int _getSecretCalls;
    private int _versionCounter;

    public FakeKeyVault()
    {
        _mock.Setup(c => c.GetPropertiesOfSecretsAsync(It.IsAny<CancellationToken>()))
            .Returns(() => ListSecrets());

        _mock.Setup(c => c.GetPropertiesOfSecretVersionsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string name, CancellationToken _) => ListSecretVersions(name));

        _mock.Setup(c => c.GetSecretAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string name, string version, CancellationToken _) => GetSecret(name, version));

        // Since Azure.Security.KeyVault.Secrets 4.12 a call such as GetSecretAsync(name) binds to this overload.
        _mock.Setup(c => c.GetSecretAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<SecretContentType?>(), It.IsAny<CancellationToken>()))
            .Returns((string name, string version, SecretContentType? _, CancellationToken _) => GetSecret(name, version));
    }

    /// <summary>The mocked client to pass to the provider under test.</summary>
    public SecretClient Client => _mock.Object;

    /// <summary>The number of secrets returned per page when listing.</summary>
    public int PageSize { get; set; } = 1;

    /// <summary>An optional hook awaited by every secret read; it lets tests control timing and concurrency.</summary>
    public Func<string, Task> OnGetSecret { get; set; }

    public int ListCalls => Volatile.Read(ref _listCalls);

    public int ListVersionsCalls => Volatile.Read(ref _listVersionsCalls);

    public int GetSecretCalls => Volatile.Read(ref _getSecretCalls);

    /// <summary>The highest number of secret reads that were in flight at the same time.</summary>
    public int MaxConcurrentGetSecrets => Volatile.Read(ref _maxConcurrentGets);

    /// <summary>The names of the secrets whose values were read, in request order.</summary>
    public IReadOnlyList<string> RequestedSecrets
    {
        get
        {
            lock (_gate)
            {
                return _requestedSecrets.ToArray();
            }
        }
    }

    /// <summary>Adds a secret, or adds a new version when the secret already exists.</summary>
    public FakeKeyVault Set(string name, string value, bool? enabled = true, DateTimeOffset? updated = null)
    {
        var version = "v" + Interlocked.Increment(ref _versionCounter);
        var id = new Uri(VaultUri, $"secrets/{name}/{version}");
        var properties = SecretModelFactory.SecretProperties(id: id, vaultUri: VaultUri, name: name, version: version, updatedOn: updated);
        properties.Enabled = enabled;
        var secret = SecretModelFactory.KeyVaultSecret(properties, value);

        lock (_gate)
        {
            if (!_secrets.TryGetValue(name, out var versions))
            {
                versions = new List<KeyVaultSecret>();
                _secrets[name] = versions;
            }

            versions.Add(secret);
        }

        return this;
    }

    /// <summary>Deletes a secret with all of its versions.</summary>
    public FakeKeyVault Remove(string name)
    {
        lock (_gate)
        {
            _secrets.Remove(name);
        }

        return this;
    }

    /// <summary>Makes the next <paramref name="count"/> requests to the vault fail.</summary>
    public FakeKeyVault FailNext(int count, Exception failure = null)
    {
        lock (_gate)
        {
            _pendingFailures = count;
            _failure = failure ?? new RequestFailedException(503, "Simulated Key Vault outage.");
        }

        return this;
    }

    private void ThrowIfFailing()
    {
        lock (_gate)
        {
            if (_pendingFailures > 0)
            {
                _pendingFailures--;
                throw _failure;
            }
        }
    }

    private static RequestFailedException NotFound(string name)
    {
        return new RequestFailedException(404, $"A secret with (name/id) {name} was not found in this key vault.");
    }

    private AsyncPageable<SecretProperties> ListSecrets()
    {
        Interlocked.Increment(ref _listCalls);
        ThrowIfFailing();

        lock (_gate)
        {
            var latest = _secrets
                .OrderBy(s => s.Key, StringComparer.Ordinal)
                .Select(s => s.Value.Last().Properties)
                .ToArray();
            return new FakePageable(latest, PageSize);
        }
    }

    private AsyncPageable<SecretProperties> ListSecretVersions(string name)
    {
        Interlocked.Increment(ref _listVersionsCalls);
        ThrowIfFailing();

        lock (_gate)
        {
            if (!_secrets.TryGetValue(name, out var versions))
            {
                throw NotFound(name);
            }

            return new FakePageable(versions.Select(v => v.Properties).ToArray(), PageSize);
        }
    }

    private async Task<Response<KeyVaultSecret>> GetSecret(string name, string version)
    {
        Interlocked.Increment(ref _getSecretCalls);
        var current = Interlocked.Increment(ref _currentGets);
        try
        {
            int observed;
            while (current > (observed = Volatile.Read(ref _maxConcurrentGets)) &&
                   Interlocked.CompareExchange(ref _maxConcurrentGets, current, observed) != observed)
            {
            }

            lock (_gate)
            {
                _requestedSecrets.Add(name);
            }

            var hook = OnGetSecret;
            if (hook != null)
            {
                await hook(name).ConfigureAwait(false);
            }

            ThrowIfFailing();

            lock (_gate)
            {
                if (!_secrets.TryGetValue(name, out var versions))
                {
                    throw NotFound(name);
                }

                var secret = version == null
                    ? versions.Last()
                    : versions.FirstOrDefault(v => v.Properties.Version == version) ?? throw NotFound(name);
                return Response.FromValue(secret, Mock.Of<Response>());
            }
        }
        finally
        {
            Interlocked.Decrement(ref _currentGets);
        }
    }

    private sealed class FakePageable : AsyncPageable<SecretProperties>
    {
        private readonly SecretProperties[] _items;
        private readonly int _pageSize;

        public FakePageable(SecretProperties[] items, int pageSize)
        {
            _items = items;
            _pageSize = Math.Max(1, pageSize);
        }

        public override async IAsyncEnumerable<Page<SecretProperties>> AsPages(
            string continuationToken = null,
            int? pageSizeHint = null)
        {
            await Task.Yield();

            if (_items.Length == 0)
            {
                yield return Page<SecretProperties>.FromValues(Array.Empty<SecretProperties>(), null, Mock.Of<Response>());
                yield break;
            }

            for (int i = 0; i < _items.Length; i += _pageSize)
            {
                var chunk = _items.Skip(i).Take(_pageSize).ToArray();
                var next = i + _pageSize < _items.Length ? (i + _pageSize).ToString() : null;
                yield return Page<SecretProperties>.FromValues(chunk, next, Mock.Of<Response>());
            }
        }
    }
}
