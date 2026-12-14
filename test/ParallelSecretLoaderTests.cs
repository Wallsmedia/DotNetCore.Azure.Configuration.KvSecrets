using Azure;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace AspNetCore.Azure.Configuration.KvSecrets.Tests;

public class ParallelSecretLoaderTests
{

    [Fact]
    public async Task ReturnsSecretsInTheOrderTheyWereAdded()
    {
        var vault = new FakeKeyVault().Set("A", "1").Set("B", "2").Set("C", "3");
        using var loader = new ParallelSecretLoader(vault.Client);

        loader.AddSecretToLoad("C");
        loader.AddSecretToLoad("A");
        loader.AddSecretToLoad("B");
        var responses = await loader.WaitForAllSecrets();

        Assert.Equal(new[] { "C", "A", "B" }, responses.Select(r => r.Value.Name));
        Assert.Equal(new[] { "3", "1", "2" }, responses.Select(r => r.Value.Value));
    }

    [Fact]
    public async Task ReturnsEmptyResultWhenNothingWasAdded()
    {
        var vault = new FakeKeyVault();
        using var loader = new ParallelSecretLoader(vault.Client);

        var responses = await loader.WaitForAllSecrets();

        Assert.Empty(responses);
        Assert.Equal(0, vault.GetSecretCalls);
    }

    [Fact]
    public async Task FaultsWhenASecretIsMissing()
    {
        var vault = new FakeKeyVault().Set("A", "1");
        using var loader = new ParallelSecretLoader(vault.Client);

        loader.AddSecretToLoad("A");
        loader.AddSecretToLoad("Missing");

        var ex = await Assert.ThrowsAsync<RequestFailedException>(() => loader.WaitForAllSecrets());
        Assert.Equal(404, ex.Status);
    }

    [Fact]
    public async Task ReturnsNullForMissingSecretWhenSkippingIsEnabled()
    {
        var vault = new FakeKeyVault().Set("A", "1");
        using var loader = new ParallelSecretLoader(vault.Client, skipMissingSecrets: true);

        loader.AddSecretToLoad("Missing");
        loader.AddSecretToLoad("A");
        var responses = await loader.WaitForAllSecrets();

        Assert.Null(responses[0]);
        Assert.Equal("1", responses[1].Value.Value);
    }

    [Fact]
    public async Task NeverRunsMoreThan32ReadsAtOnce()
    {
        var vault = new FakeKeyVault { OnGetSecret = _ => Task.Delay(20) };
        for (int i = 0; i < 80; i++)
        {
            vault.Set("Secret" + i, "Value" + i);
        }

        using var loader = new ParallelSecretLoader(vault.Client);
        for (int i = 0; i < 80; i++)
        {
            loader.AddSecretToLoad("Secret" + i);
        }

        var responses = await loader.WaitForAllSecrets();

        Assert.Equal(80, responses.Length);
        Assert.InRange(vault.MaxConcurrentGetSecrets, 2, 32);
    }

    [Fact]
    public void DisposeCanBeCalledRepeatedly()
    {
        var loader = new ParallelSecretLoader(new FakeKeyVault().Client);

        loader.Dispose();
        loader.Dispose();
    }
}
