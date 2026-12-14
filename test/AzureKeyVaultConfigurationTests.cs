// Copyright (c) Microsoft Corporation. All rights reserved.
// Licensed under the MIT License.

using Azure;
using Azure.Core.TestFramework;
using Azure.Security.KeyVault.Secrets;
using Microsoft.Extensions.Primitives;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace AspNetCore.Azure.Configuration.KvSecrets.Tests;

/// <summary>
/// Tests of <see cref="AzureKvConfigurationProvider"/> running against the in-memory <see cref="FakeKeyVault"/>.
/// Retries are disabled by default, so any unexpected failure surfaces immediately instead of after the
/// production retry delays.
/// </summary>
public class AzureKeyVaultConfigurationTests
{
    private static readonly TimeSpan NoReloadDelay = TimeSpan.FromMilliseconds(2);

    private static AzureKvConfigurationOptions CreateOptions(Action<AzureKvConfigurationOptions> configure = null)
    {
        var options = new AzureKvConfigurationOptions
        {
            ConfigurationSectionPrefix = null,
            AzureErrorReloadTimes = 0,
            AzureErrorReloadDelay = 0,
        };
        configure?.Invoke(options);
        return options;
    }

    private static AzureKvConfigurationProvider CreateProvider(FakeKeyVault vault, Action<AzureKvConfigurationOptions> configure = null)
    {
        return new AzureKvConfigurationProvider(vault.Client, CreateOptions(configure));
    }

    private static Dictionary<string, string> Snapshot(AzureKvConfigurationProvider provider)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        CollectKeys(provider, null, result);
        return result;
    }

    private static void CollectKeys(AzureKvConfigurationProvider provider, string parentPath, Dictionary<string, string> result)
    {
        foreach (var child in provider.GetChildKeys(Enumerable.Empty<string>(), parentPath).Distinct())
        {
            var path = parentPath == null ? child : parentPath + ":" + child;
            if (provider.TryGet(path, out var value))
            {
                result[path] = value;
            }

            CollectKeys(provider, path, result);
        }
    }

    #region Full load

    [Fact]
    public void LoadsAllSecretsFromVaultIntoSection()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1").Set("Secret2", "Value2");

        using var provider = CreateProvider(vault, o => o.ConfigurationSectionPrefix = "secrets");
        provider.Load();

        Assert.Equal(new[] { "secrets" }, provider.GetChildKeys(Enumerable.Empty<string>(), null).Distinct());
        Assert.Equal("Value1", provider.Get("secrets:Secret1"));
        Assert.Equal("Value2", provider.Get("secrets:Secret2"));
    }

    [Fact]
    public void UsesDefaultSectionPrefix()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1");

        using var provider = new AzureKvConfigurationProvider(vault.Client, new AzureKvConfigurationOptions());
        provider.Load();

        Assert.Equal("Value1", provider.Get("secrets:Secret1"));
    }

    [Fact]
    public void LoadsAllSecretsFromVaultIntoEncodedSection()
    {
        var vault = new FakeKeyVault().Set("secrets--Secret1", "Value1").Set("secrets--Secret2", "Value2");

        using var provider = CreateProvider(vault);
        provider.Load();

        Assert.Equal(new[] { "secrets" }, provider.GetChildKeys(Enumerable.Empty<string>(), null).Distinct());
        Assert.Equal("Value1", provider.Get("secrets:Secret1"));
        Assert.Equal("Value2", provider.Get("secrets:Secret2"));
    }

    [Fact]
    public void ReplaceDoubleMinusInKeyName()
    {
        var vault = new FakeKeyVault().Set("Section--Secret1", "Value1");

        using var provider = CreateProvider(vault);
        provider.Load();

        Assert.Equal("Value1", provider.Get("Section:Secret1"));
    }

    [Fact]
    public void UsesCustomSecretNameEncoder()
    {
        var vault = new FakeKeyVault().Set("Section__Secret1", "Value1");

        using var provider = CreateProvider(vault, o =>
        {
            o.ConfigurationSectionPrefix = "app";
            o.KeyVaultSecretNameEncoder = name => name.Replace("__", ":");
        });
        provider.Load();

        Assert.Equal("Value1", provider.Get("app:Section:Secret1"));
    }

    [Fact]
    public void ConfigurationKeysAreCaseInsensitive()
    {
        var vault = new FakeKeyVault().Set("MySecret", "Value1");

        using var provider = CreateProvider(vault);
        provider.Load();

        Assert.Equal("Value1", provider.Get("mysecret"));
        Assert.Equal("Value1", provider.Get("MYSECRET"));
    }

    [Fact]
    public void LoadsLatestVersionOfSecret()
    {
        var vault = new FakeKeyVault()
            .Set("Secret1", "OldValue", updated: DateTimeOffset.UtcNow.AddDays(-1))
            .Set("Secret1", "NewValue", updated: DateTimeOffset.UtcNow);

        using var provider = CreateProvider(vault);
        provider.Load();

        Assert.Equal("NewValue", provider.Get("Secret1"));
    }

    [Fact]
    public void LoadsAllPagesOfSecrets()
    {
        var vault = new FakeKeyVault { PageSize = 3 };
        for (int i = 0; i < 10; i++)
        {
            vault.Set("Secret" + i, "Value" + i);
        }

        using var provider = CreateProvider(vault);
        provider.Load();

        for (int i = 0; i < 10; i++)
        {
            Assert.Equal("Value" + i, provider.Get("Secret" + i));
        }
    }

    [Fact]
    public void LoadsNothingFromEmptyVault()
    {
        var vault = new FakeKeyVault();

        using var provider = CreateProvider(vault);
        provider.Load();

        Assert.Empty(Snapshot(provider));
        Assert.Equal(1, vault.ListCalls);
        Assert.Equal(0, vault.GetSecretCalls);
    }

    [Fact]
    public void DoesNotLoadDisabledItems()
    {
        var vault = new FakeKeyVault()
            .Set("Secret1", "Value1")
            .Set("Secret2", "Value2", enabled: false)
            .Set("Secret3", "Value3", enabled: null);

        using var provider = CreateProvider(vault);
        provider.Load();

        Assert.Equal(new Dictionary<string, string> { ["Secret1"] = "Value1" }, Snapshot(provider));
        Assert.Throws<InvalidOperationException>(() => provider.Get("Secret2"));
        Assert.Throws<InvalidOperationException>(() => provider.Get("Secret3"));
        Assert.Equal(new[] { "Secret1" }, vault.RequestedSecrets);
    }

    #endregion

    #region Filtered load

    [Fact]
    public void DoesNotLoadFilteredItems()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1").Set("Secret2", "Value2");

        using var provider = CreateProvider(vault, o => o.VaultSecrets = new List<string> { "Secret1" });
        provider.Load();

        Assert.Equal(new Dictionary<string, string> { ["Secret1"] = "Value1" }, Snapshot(provider));
        Assert.Equal(0, vault.ListCalls);
        Assert.Equal(new[] { "Secret1" }, vault.RequestedSecrets);
    }

    [Fact]
    public void DoesNotLoadFilteredAndRemapItems()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1").Set("Secret2", "Value2");

        using var provider = CreateProvider(vault, o => o.VaultSecretMap = new Dictionary<string, string> { ["Secret1"] = "SecretMap" });
        provider.Load();

        Assert.Equal(new Dictionary<string, string> { ["SecretMap"] = "Value1" }, Snapshot(provider));
    }

    [Fact]
    public void LoadsListedAndRemappedSecretsTogether()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1").Set("Secret2", "Value2").Set("Secret3", "Value3");

        using var provider = CreateProvider(vault, o =>
        {
            o.VaultSecrets = new List<string> { "Secret1" };
            o.VaultSecretMap = new Dictionary<string, string> { ["Secret2"] = "Renamed" };
        });
        provider.Load();

        Assert.Equal(
            new Dictionary<string, string> { ["Secret1"] = "Value1", ["Renamed"] = "Value2" },
            Snapshot(provider));
    }

    [Fact]
    public void RemappedSecretGetsSectionPrefix()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1");

        using var provider = CreateProvider(vault, o =>
        {
            o.ConfigurationSectionPrefix = "app";
            o.VaultSecretMap = new Dictionary<string, string> { ["Secret1"] = "Renamed--Name" };
        });
        provider.Load();

        Assert.Equal("Value1", provider.Get("app:Renamed:Name"));
    }

    [Fact]
    public void FilteredLoadSkipsDisabledSecret()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1", enabled: false);

        using var provider = CreateProvider(vault, o => o.VaultSecrets = new List<string> { "Secret1" });
        provider.Load();

        Assert.Empty(Snapshot(provider));
        Assert.Equal(0, vault.GetSecretCalls);
    }

    [Fact]
    public void FilteredLoadOfMissingSecretFailsWithNotFound()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1");

        using var provider = CreateProvider(vault, o => o.VaultSecrets = new List<string> { "Missing" });

        var ex = Assert.Throws<RequestFailedException>(() => provider.Load());
        Assert.Equal(404, ex.Status);
    }

    #endregion

    #region Reload

    [Fact]
    public void SupportsReload()
    {
        var updated = DateTimeOffset.UtcNow;
        var vault = new FakeKeyVault().Set("Secret1", "Value1", updated: updated);

        using var provider = CreateProvider(vault);
        provider.Load();
        Assert.Equal("Value1", provider.Get("Secret1"));

        vault.Set("Secret1", "Value2", updated: updated.AddSeconds(1));
        provider.Load();

        Assert.Equal("Value2", provider.Get("Secret1"));
    }

    [Fact]
    public void ReloadDoesNotRefetchUnchangedSecrets()
    {
        var updated = DateTimeOffset.UtcNow;
        var vault = new FakeKeyVault().Set("Secret1", "Value1", updated: updated);

        using var provider = CreateProvider(vault);
        provider.Load();
        provider.Load();

        Assert.Equal(2, vault.ListCalls);
        Assert.Equal(1, vault.GetSecretCalls);
    }

    private sealed class ReloadProbe
    {
        public int Fired;
    }

    private static ReloadControlKeyVaultProvider CreateReloading(FakeKeyVault vault, ReloadProbe probe)
    {
        var provider = new ReloadControlKeyVaultProvider(vault.Client, CreateOptions(o => o.ReloadInterval = NoReloadDelay));
        ChangeToken.OnChange(() => provider.GetReloadToken(), () => Interlocked.Increment(ref probe.Fired));
        return provider;
    }

    private static async Task ReloadAsync(ReloadControlKeyVaultProvider provider)
    {
        provider.Release();
        await provider.Wait();
    }

    [Fact]
    public async Task SupportsAutoReload()
    {
        var updated = DateTimeOffset.UtcNow;
        var vault = new FakeKeyVault().Set("Secret1", "Value1", updated: updated);
        var probe = new ReloadProbe();

        using var provider = CreateReloading(vault, probe);
        provider.Load();
        Assert.Equal("Value1", provider.Get("Secret1"));
        await provider.Wait();

        vault.Set("Secret1", "Value2", updated: updated.AddSeconds(1));
        await ReloadAsync(provider);

        Assert.Equal("Value2", provider.Get("Secret1"));
        Assert.Equal(1, probe.Fired);
    }

    [Fact]
    public async Task DoesntReloadUnchanged()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1", updated: DateTimeOffset.UtcNow);
        var probe = new ReloadProbe();

        using var provider = CreateReloading(vault, probe);
        provider.Load();
        await provider.Wait();

        await ReloadAsync(provider);

        Assert.Equal("Value1", provider.Get("Secret1"));
        Assert.Equal(0, probe.Fired);
    }

    [Fact]
    public async Task SupportsReloadOnRemove()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1").Set("Secret2", "Value2");
        var probe = new ReloadProbe();

        using var provider = CreateReloading(vault, probe);
        provider.Load();
        Assert.Equal("Value2", provider.Get("Secret2"));
        await provider.Wait();

        vault.Remove("Secret2");
        await ReloadAsync(provider);

        Assert.Throws<InvalidOperationException>(() => provider.Get("Secret2"));
        Assert.Equal("Value1", provider.Get("Secret1"));
        Assert.Equal(1, probe.Fired);
    }

    [Fact]
    public async Task SupportsReloadOnEnabledChange()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1").Set("Secret2", "Value2");
        var probe = new ReloadProbe();

        using var provider = CreateReloading(vault, probe);
        provider.Load();
        Assert.Equal("Value2", provider.Get("Secret2"));
        await provider.Wait();

        vault.Set("Secret2", "Value2", enabled: false);
        await ReloadAsync(provider);

        Assert.Throws<InvalidOperationException>(() => provider.Get("Secret2"));
        Assert.Equal(1, probe.Fired);
    }

    [Fact]
    public async Task SupportsReloadOnAdd()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1");
        var probe = new ReloadProbe();

        using var provider = CreateReloading(vault, probe);
        provider.Load();
        Assert.Equal("Value1", provider.Get("Secret1"));
        await provider.Wait();

        vault.Set("Secret2", "Value2");
        await ReloadAsync(provider);

        Assert.Equal("Value1", provider.Get("Secret1"));
        Assert.Equal("Value2", provider.Get("Secret2"));
        Assert.Equal(1, probe.Fired);
    }

    [Fact]
    public async Task KeepsPollingAfterTransientFailure()
    {
        var updated = DateTimeOffset.UtcNow;
        var vault = new FakeKeyVault().Set("Secret1", "Value1", updated: updated);
        var probe = new ReloadProbe();

        using var provider = CreateReloading(vault, probe);
        provider.Load();
        await provider.Wait();

        vault.FailNext(1);
        await ReloadAsync(provider);

        vault.Set("Secret1", "Value2", updated: updated.AddSeconds(1));
        await ReloadAsync(provider);

        Assert.Equal("Value2", provider.Get("Secret1"));
    }

    [Fact]
    public void DoesNotPollWithoutReloadInterval()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1");

        using var provider = new ReloadControlKeyVaultProvider(vault.Client, CreateOptions());
        provider.Load();

        Assert.Equal(0, provider.WaitForReloadCalls);
    }

    #endregion

    #region Failure handling

    [Fact]
    public void LoadRetriesAfterTransientFailures()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1").FailNext(2);

        using var provider = CreateProvider(vault, o => o.AzureErrorReloadTimes = 2);
        provider.Load();

        Assert.Equal("Value1", provider.Get("Secret1"));
        Assert.Equal(3, vault.ListCalls);
    }

    [Fact]
    public void LoadRethrowsWhenRetriesAreExhausted()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1").FailNext(100);

        using var provider = CreateProvider(vault, o => o.AzureErrorReloadTimes = 2);

        var ex = Assert.Throws<RequestFailedException>(() => provider.Load());
        Assert.Equal(503, ex.Status);
        Assert.Equal(3, vault.ListCalls);
    }

    [Fact]
    public void LoadDoesNotRetryWhenRetriesAreDisabled()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1").FailNext(100);

        using var provider = CreateProvider(vault);

        Assert.Throws<RequestFailedException>(() => provider.Load());
        Assert.Equal(1, vault.ListCalls);
    }

    [Fact]
    public void LoadRetriesFailedSecretRead()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1");
        int reads = 0;
        vault.OnGetSecret = _ =>
        {
            if (Interlocked.Increment(ref reads) == 1)
            {
                throw new RequestFailedException(429, "Too many requests.");
            }

            return Task.CompletedTask;
        };

        using var provider = CreateProvider(vault, o => o.AzureErrorReloadTimes = 1);
        provider.Load();

        Assert.Equal("Value1", provider.Get("Secret1"));
    }

    #endregion

    #region Parallelism

    [Fact]
    public async Task LoadsSecretsInParallel()
    {
        var bothRequested = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = 2;
        var vault = new FakeKeyVault().Set("Secret1", "Value1").Set("Secret2", "Value2");
        vault.OnGetSecret = async _ =>
        {
            if (Interlocked.Decrement(ref pending) == 0)
            {
                bothRequested.SetResult(null);
            }

            // Completes only when both reads are in flight at the same time.
            await bothRequested.Task.TimeoutAfter(TimeSpan.FromSeconds(10));
        };

        using var provider = CreateProvider(vault);
        provider.Load();
        await bothRequested.Task;

        Assert.Equal("Value1", provider.Get("Secret1"));
        Assert.Equal("Value2", provider.Get("Secret2"));
        Assert.Equal(2, vault.MaxConcurrentGetSecrets);
    }

    [Fact]
    public void LimitsMaxParallelism()
    {
        const int count = 100;
        var vault = new FakeKeyVault { PageSize = 10 };
        for (int i = 0; i < count; i++)
        {
            vault.Set("Secret" + i, i.ToString());
        }

        vault.OnGetSecret = _ => Task.Delay(30);

        using var provider = CreateProvider(vault);
        provider.Load();

        for (int i = 0; i < count; i++)
        {
            Assert.Equal(i.ToString(), provider.Get("Secret" + i));
        }

        Assert.InRange(vault.MaxConcurrentGetSecrets, 2, 32);
    }

    #endregion

    #region Constructors

    [Fact]
    public void ConstructorThrowsForNullOptions()
    {
        Assert.Throws<ArgumentNullException>(() => new AzureKvConfigurationProvider(null));
        Assert.Throws<ArgumentNullException>(() => new AzureKvConfigurationProvider(new FakeKeyVault().Client, null));
    }

    [Fact]
    public void ConstructorThrowsForMissingCredentialAndVaultUri()
    {
        var withoutCredential = new AzureKvConfigurationOptions { VaultUri = new Uri("https://fake.vault.azure.net/") };
        var withoutVaultUri = new AzureKvConfigurationOptions { Credential = new FakeCredential() };

        Assert.Throws<ArgumentNullException>(() => new AzureKvConfigurationProvider(new AzureKvConfigurationOptions()));
        Assert.Throws<ArgumentNullException>(() => new AzureKvConfigurationProvider(withoutCredential));
        Assert.Throws<ArgumentNullException>(() => new AzureKvConfigurationProvider(withoutVaultUri));
    }

    [Fact]
    public void ConstructorThrowsForNullKeyVaultSecretNameEncoder()
    {
        var options = new AzureKvConfigurationOptions
        {
            VaultUri = new Uri("https://fake.vault.azure.net/"),
            Credential = new FakeCredential(),
            KeyVaultSecretNameEncoder = null,
        };

        Assert.Throws<ArgumentNullException>(() => new AzureKvConfigurationProvider(options));
        Assert.Throws<ArgumentNullException>(() => new AzureKvConfigurationProvider(new FakeKeyVault().Client, options));
    }

    [Fact]
    public void ConstructorAcceptsNullSecretLists()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1");

        using var provider = CreateProvider(vault, o =>
        {
            o.VaultSecrets = null;
            o.VaultSecretMap = null;
        });
        provider.Load();

        Assert.Equal("Value1", provider.Get("Secret1"));
    }

    [Fact]
    public void ConstructorWithCredentialDoesNotConnect()
    {
        var credential = new FakeCredential();
        var options = new AzureKvConfigurationOptions
        {
            VaultUri = new Uri("https://fake.vault.azure.net/"),
            Credential = credential,
        };

        using var provider = new AzureKvConfigurationProvider(options);

        Assert.Equal(0, credential.TokenRequests);
    }

    [Fact]
    public void DisposeIsSafeToCallAfterLoad()
    {
        var vault = new FakeKeyVault().Set("Secret1", "Value1");

        var provider = CreateProvider(vault);
        provider.Load();

        provider.Dispose();
    }

    #endregion

    private class ReloadControlKeyVaultProvider : AzureKvConfigurationProvider
    {
        private TaskCompletionSource<object> _releaseTaskCompletionSource = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource<object> _signalTaskCompletionSource = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _waitForReloadCalls;

        public ReloadControlKeyVaultProvider(SecretClient secretClient, AzureKvConfigurationOptions options) : base(secretClient, options)
        {
        }

        public int WaitForReloadCalls => Volatile.Read(ref _waitForReloadCalls);

        protected override async Task WaitForReload()
        {
            Interlocked.Increment(ref _waitForReloadCalls);
            _signalTaskCompletionSource.SetResult(null);
            await _releaseTaskCompletionSource.Task.TimeoutAfter(TimeSpan.FromSeconds(10));
        }

        public async Task Wait()
        {
            await _signalTaskCompletionSource.Task.TimeoutAfter(TimeSpan.FromSeconds(10));
        }

        public void Release()
        {
            if (!_signalTaskCompletionSource.Task.IsCompleted)
            {
                throw new InvalidOperationException("Provider is not waiting for reload");
            }

            var releaseTaskCompletionSource = _releaseTaskCompletionSource;
            _releaseTaskCompletionSource = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
            _signalTaskCompletionSource = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
            releaseTaskCompletionSource.SetResult(null);
        }
    }
}
