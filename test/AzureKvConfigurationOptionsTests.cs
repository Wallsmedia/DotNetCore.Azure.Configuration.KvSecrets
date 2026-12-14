using Microsoft.Extensions.Configuration;
using System;
using Xunit;

namespace AspNetCore.Azure.Configuration.KvSecrets.Tests;

public class AzureKvConfigurationOptionsTests
{
    [Fact]
    public void HasExpectedDefaults()
    {
        var options = new AzureKvConfigurationOptions();

        Assert.Null(options.VaultUri);
        Assert.Null(options.Credential);
        Assert.Empty(options.VaultSecrets);
        Assert.Empty(options.VaultSecretMap);
        Assert.Equal(AzureKvConfigurationOptions.ConfigurationSectionPrefixDefault, options.ConfigurationSectionPrefix);
        Assert.Equal("secrets", options.ConfigurationSectionPrefix);
        Assert.Null(options.ReloadInterval);
        Assert.Equal(12, options.AzureErrorReloadTimes);
        Assert.Equal(5, options.AzureErrorReloadDelay);
        Assert.NotNull(options.KeyVaultSecretNameEncoder);
    }

    [Fact]
    public void InstancesDoNotShareCollections()
    {
        var first = new AzureKvConfigurationOptions();
        var second = new AzureKvConfigurationOptions();

        first.VaultSecrets.Add("Secret1");
        first.VaultSecretMap["Secret1"] = "Renamed";

        Assert.Empty(second.VaultSecrets);
        Assert.Empty(second.VaultSecretMap);
    }

    [Theory]
    [InlineData("Section--Name", "Section:Name")]
    [InlineData("A--B--C", "A:B:C")]
    [InlineData("Plain", "Plain")]
    [InlineData("single-dash", "single-dash")]
    [InlineData("", "")]
    public void DefaultEncoderReplacesDoubleMinusWithKeyDelimiter(string secretName, string expected)
    {
        var options = new AzureKvConfigurationOptions();

        Assert.Equal(expected, options.KeyVaultSecretNameEncoder(secretName));
        Assert.Equal(":", ConfigurationPath.KeyDelimiter);
    }

    [Fact]
    public void ReloadIntervalCanBeConfigured()
    {
        var options = new AzureKvConfigurationOptions { ReloadInterval = TimeSpan.FromMinutes(5) };

        Assert.Equal(TimeSpan.FromMinutes(5), options.ReloadInterval);
    }
}
