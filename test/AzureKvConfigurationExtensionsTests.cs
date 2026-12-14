using Microsoft.Extensions.Configuration;
using System;
using System.Linq;
using Xunit;

namespace AspNetCore.Azure.Configuration.KvSecrets.Tests;

public class AzureKvConfigurationExtensionsTests
{
    private static readonly Uri VaultUri = new Uri("https://fake.vault.azure.net/");
    private static readonly Uri OtherVaultUri = new Uri("https://other.vault.azure.net/");

    private static AzureKvConfigurationSource SingleSource(IConfigurationBuilder builder)
    {
        return Assert.Single(builder.Sources.OfType<AzureKvConfigurationSource>());
    }

    [Fact]
    public void AddsSourceForVaultUriAndCredential()
    {
        var builder = new ConfigurationBuilder();
        var credential = new FakeCredential();

        var returned = builder.AddAzureKeyVault(VaultUri, credential);

        Assert.Same(builder, returned);
        using var provider = Assert.IsType<AzureKvConfigurationProvider>(SingleSource(builder).Build(builder));
        Assert.Equal(0, credential.TokenRequests);
    }

    [Fact]
    public void AddsSourceForVaultUriCredentialAndOptions()
    {
        var builder = new ConfigurationBuilder();
        var options = new AzureKvConfigurationOptions { ConfigurationSectionPrefix = "kv" };

        builder.AddAzureKeyVault(VaultUri, new FakeCredential(), options);

        Assert.Equal(VaultUri, options.VaultUri);
        Assert.NotNull(options.Credential);
        Assert.Equal("kv", options.ConfigurationSectionPrefix);
        SingleSource(builder);
    }

    [Fact]
    public void ExplicitVaultUriOverridesOptions()
    {
        var builder = new ConfigurationBuilder();
        var options = new AzureKvConfigurationOptions { VaultUri = OtherVaultUri };

        builder.AddAzureKeyVault(VaultUri, new FakeCredential(), options);

        Assert.Equal(VaultUri, options.VaultUri);
    }

    [Fact]
    public void AddsSourceForCredentialAndOptionsWithVaultUri()
    {
        var builder = new ConfigurationBuilder();
        var credential = new FakeCredential();
        var options = new AzureKvConfigurationOptions { VaultUri = VaultUri };

        builder.AddAzureKeyVault(credential, options);

        Assert.Same(credential, options.Credential);
        SingleSource(builder);
    }

    [Fact]
    public void ThrowsWhenVaultUriIsMissing()
    {
        var builder = new ConfigurationBuilder();

        Assert.Throws<ArgumentNullException>(() => builder.AddAzureKeyVault(new FakeCredential(), new AzureKvConfigurationOptions()));
        Assert.Throws<ArgumentNullException>(() => builder.AddAzureKeyVault(new FakeCredential(), null));
        Assert.Empty(builder.Sources);
    }

    [Fact]
    public void ThrowsWhenCredentialIsMissing()
    {
        var builder = new ConfigurationBuilder();

        Assert.Throws<ArgumentNullException>(() => builder.AddAzureKeyVault(VaultUri, null));
        Assert.Throws<ArgumentNullException>(() => builder.AddAzureKeyVault(VaultUri, null, new AzureKvConfigurationOptions()));
        Assert.Empty(builder.Sources);
    }

    [Fact]
    public void ThrowsWhenBuilderIsNull()
    {
        IConfigurationBuilder builder = null;

        Assert.Throws<ArgumentNullException>(() => builder.AddAzureKeyVault(VaultUri, new FakeCredential()));
    }

    [Fact]
    public void ThrowsWhenSecretNameEncoderIsMissing()
    {
        var builder = new ConfigurationBuilder();
        var options = new AzureKvConfigurationOptions { KeyVaultSecretNameEncoder = null };

        Assert.Throws<ArgumentNullException>(() => builder.AddAzureKeyVault(VaultUri, new FakeCredential(), options));
    }

    [Fact]
    public void SourceBuildsProviderThatLoadsOnlyOnDemand()
    {
        var credential = new FakeCredential();
        var options = new AzureKvConfigurationOptions { VaultUri = VaultUri, Credential = credential };
        var source = new AzureKvConfigurationSource(options);

        using var provider = Assert.IsType<AzureKvConfigurationProvider>(source.Build(new ConfigurationBuilder()));

        Assert.Equal(0, credential.TokenRequests);
        Assert.Empty(provider.GetChildKeys(Enumerable.Empty<string>(), null));
    }
}
