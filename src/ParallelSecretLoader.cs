using Azure;
using Azure.Security.KeyVault.Secrets;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AspNetCore.Azure.Configuration.KvSecrets;

/// <summary>
/// Loads Azure Key Vault secrets in parallel with a configurable level of concurrency.
/// </summary>
public class ParallelSecretLoader : IDisposable
{
    private const int ParallelismLevel = 32;
    private readonly SecretClient _client;
    private readonly SemaphoreSlim _semaphore;
    private readonly List<Task<Response<KeyVaultSecret>>> _tasks;
    private readonly bool _skipMissingSecrets;

    /// <summary>
    /// Initializes a new instance of the <see cref="ParallelSecretLoader"/> class.
    /// </summary>
    /// <remarks>At most 32 secrets are requested from the Key Vault concurrently.</remarks>
    /// <param name="client">The <see cref="SecretClient"/> used to retrieve the secrets.</param>
    /// <param name="skipMissingSecrets">
    /// When <c>true</c>, a secret that is not found (HTTP 404), for example deleted after it was listed,
    /// yields a <c>null</c> response instead of faulting the whole load.
    /// </param>
    public ParallelSecretLoader(SecretClient client, bool skipMissingSecrets = false)
    {
        _client = client;
        _skipMissingSecrets = skipMissingSecrets;
        _semaphore = new SemaphoreSlim(ParallelismLevel, ParallelismLevel);
        _tasks = new List<Task<Response<KeyVaultSecret>>>();
    }

    /// <summary>
    /// Starts loading a secret; the request is queued behind the concurrency limit.
    /// </summary>
    /// <param name="secretName">The name of the secret to load.</param>
    public void AddSecretToLoad(string secretName)
    {
        _tasks.Add(GetVaultSecretAsync(secretName));
    }

    private async Task<Response<KeyVaultSecret>> GetVaultSecretAsync(string secretName)
    {
        await _semaphore.WaitAsync().ConfigureAwait(false);
        try
        {
            return await _client.GetSecretAsync(secretName).ConfigureAwait(false);
        }
        catch (RequestFailedException ex) when (_skipMissingSecrets && ex.Status == 404)
        {
            return null;
        }
        finally
        {
            _semaphore.Release();
        }
    }

    /// <summary>
    /// Waits until all the added secrets are loaded.
    /// </summary>
    /// <returns>
    /// A task whose result contains the <see cref="Response{T}"/> of each loaded <see cref="KeyVaultSecret"/>, in the order they were added.
    /// The task faults if any of the requests fails. Skipped missing secrets (see the constructor) are <c>null</c> entries.
    /// </returns>
    public Task<Response<KeyVaultSecret>[]> WaitForAllSecrets()
    {
        return Task.WhenAll(_tasks);
    }

    /// <summary>
    /// Releases the resources used by the <see cref="ParallelSecretLoader"/>.
    /// </summary>
    public void Dispose()
    {
        _semaphore?.Dispose();
        GC.SuppressFinalize(this);
    }
}