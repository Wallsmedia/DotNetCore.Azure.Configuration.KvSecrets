using Azure.Core;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace AspNetCore.Azure.Configuration.KvSecrets.Tests;

/// <summary>
/// A <see cref="TokenCredential"/> that never talks to Microsoft Entra ID; it hands out a dummy token and counts the requests.
/// </summary>
public sealed class FakeCredential : TokenCredential
{
    private int _tokenRequests;

    public int TokenRequests => Volatile.Read(ref _tokenRequests);

    public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _tokenRequests);
        return new AccessToken("fake-token", DateTimeOffset.UtcNow.AddHours(1));
    }

    public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
    {
        return new ValueTask<AccessToken>(GetToken(requestContext, cancellationToken));
    }
}
