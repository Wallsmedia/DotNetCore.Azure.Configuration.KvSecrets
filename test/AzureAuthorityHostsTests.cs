using System;
using Xunit;

namespace AspNetCore.Azure.Configuration.KvSecrets.Tests;

public class AzureAuthorityHostsTests
{
    [Fact]
    public void ExposesWellKnownAuthorityHosts()
    {
        Assert.Equal(new Uri("https://login.microsoftonline.com/"), AzureAuthorityHosts.AzurePublicCloud);
        Assert.Equal(new Uri("https://login.chinacloudapi.cn/"), AzureAuthorityHosts.AzureChina);
        Assert.Equal(new Uri("https://login.microsoftonline.de/"), AzureAuthorityHosts.AzureGermany);
        Assert.Equal(new Uri("https://login.microsoftonline.us/"), AzureAuthorityHosts.AzureGovernment);
    }

    [Theory]
    [InlineData("https://login.microsoftonline.com/", "https://management.core.windows.net//.default")]
    [InlineData("https://login.chinacloudapi.cn/", "https://management.core.chinacloudapi.cn//.default")]
    [InlineData("https://login.microsoftonline.de/", "https://management.core.cloudapi.de//.default")]
    [InlineData("https://login.microsoftonline.us/", "https://management.core.usgovcloudapi.net//.default")]
    public void ReturnsDefaultScopeForEachCloud(string authorityHost, string expectedScope)
    {
        Assert.Equal(expectedScope, AzureAuthorityHosts.GetDefaultScope(new Uri(authorityHost)));
    }

    [Fact]
    public void ReturnsNullScopeForUnknownHost()
    {
        Assert.Null(AzureAuthorityHosts.GetDefaultScope(new Uri("https://login.example.com/")));
    }

    [Fact]
    public void BuildsDeviceCodeRedirectUri()
    {
        var redirect = AzureAuthorityHosts.GetDeviceCodeRedirectUri(AzureAuthorityHosts.AzureGovernment);

        Assert.Equal(new Uri("https://login.microsoftonline.us/common/oauth2/nativeclient"), redirect);
    }
}
