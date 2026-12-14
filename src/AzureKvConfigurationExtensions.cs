using AspNetCore.Azure.Configuration.KvSecrets;
using Azure.Core;
using System;


namespace Microsoft.Extensions.Configuration;
#pragma warning restore

/// <summary>
/// Extension methods that register the Azure Key Vault secrets <see cref="AzureKvConfigurationProvider"/>
/// with an <see cref="IConfigurationBuilder"/>.
/// </summary>
public static class AzureKvConfigurationExtensions
{
    /// <summary>
    /// Adds an <see cref="IConfigurationProvider"/> that reads configuration values from Azure Key Vault secrets,
    /// using default <see cref="AzureKvConfigurationOptions"/>.
    /// </summary>
    /// <param name="configurationBuilder">The <see cref="IConfigurationBuilder"/> to add the provider to.</param>
    /// <param name="vaultUri">The URI of the Azure Key Vault.</param>
    /// <param name="credential">The <see cref="TokenCredential"/> used to authenticate with the Key Vault.</param>
    /// <returns>The same <see cref="IConfigurationBuilder"/> instance, to allow call chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configurationBuilder"/>, <paramref name="vaultUri"/> or <paramref name="credential"/> is <see langword="null"/>.</exception>
    public static IConfigurationBuilder AddAzureKeyVault(
        this IConfigurationBuilder configurationBuilder,
        Uri vaultUri,
        TokenCredential credential)
    {
        return AddAzureKeyVault(configurationBuilder, vaultUri, credential, new AzureKvConfigurationOptions());
    }

    /// <summary>
    /// Adds an <see cref="IConfigurationProvider"/> that reads configuration values from Azure Key Vault secrets.
    /// The Key Vault URI is taken from <see cref="AzureKvConfigurationOptions.VaultUri"/>.
    /// </summary>
    /// <param name="configurationBuilder">The <see cref="IConfigurationBuilder"/> to add the provider to.</param>
    /// <param name="credential">The <see cref="TokenCredential"/> used to authenticate with the Key Vault.
    /// It overrides <see cref="AzureKvConfigurationOptions.Credential"/>.</param>
    /// <param name="options">The <see cref="AzureKvConfigurationOptions"/> to use; if <see langword="null"/>, default options are used.</param>
    /// <returns>The same <see cref="IConfigurationBuilder"/> instance, to allow call chaining.</returns>
    /// <exception cref="ArgumentNullException">A required argument, such as <paramref name="configurationBuilder"/>, <paramref name="credential"/>
    /// or the Key Vault URI in <paramref name="options"/>, is <see langword="null"/>.</exception>
    public static IConfigurationBuilder AddAzureKeyVault(
        this IConfigurationBuilder configurationBuilder,
        TokenCredential credential,
        AzureKvConfigurationOptions options)
    {
        options = options ?? new AzureKvConfigurationOptions();
        options.Credential = credential;
        return configurationBuilder.AddAzureKeyVault(options);
    }

    /// <summary>
    /// Adds an <see cref="IConfigurationProvider"/> that reads configuration values from Azure Key Vault secrets.
    /// </summary>
    /// <param name="configurationBuilder">The <see cref="IConfigurationBuilder"/> to add the provider to.</param>
    /// <param name="vaultUri">The URI of the Azure Key Vault. It overrides <see cref="AzureKvConfigurationOptions.VaultUri"/>.</param>
    /// <param name="credential">The <see cref="TokenCredential"/> used to authenticate with the Key Vault.
    /// It overrides <see cref="AzureKvConfigurationOptions.Credential"/>.</param>
    /// <param name="options">The <see cref="AzureKvConfigurationOptions"/> to use; if <see langword="null"/>, default options are used.</param>
    /// <returns>The same <see cref="IConfigurationBuilder"/> instance, to allow call chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configurationBuilder"/>, <paramref name="vaultUri"/> or <paramref name="credential"/> is <see langword="null"/>.</exception>
    public static IConfigurationBuilder AddAzureKeyVault(
        this IConfigurationBuilder configurationBuilder,
        Uri vaultUri,
        TokenCredential credential,
        AzureKvConfigurationOptions options)
    {
        options = options ?? new AzureKvConfigurationOptions();
        options.VaultUri = vaultUri;
        options.Credential = credential;
        return configurationBuilder.AddAzureKeyVault(options);
    }

    /// <summary>
    /// Validates the options and adds an <see cref="AzureKvConfigurationSource"/> to the builder.
    /// </summary>
    /// <param name="configurationBuilder">The <see cref="IConfigurationBuilder"/> to add the source to.</param>
    /// <param name="options">The fully populated <see cref="AzureKvConfigurationOptions"/>.</param>
    /// <returns>The same <see cref="IConfigurationBuilder"/> instance, to allow call chaining.</returns>
    internal static IConfigurationBuilder AddAzureKeyVault(this IConfigurationBuilder configurationBuilder, AzureKvConfigurationOptions options)
    {
        Argument.AssertNotNull(configurationBuilder, nameof(configurationBuilder));
        Argument.AssertNotNull(options, nameof(options));
        Argument.AssertNotNull(options.VaultUri, $"{nameof(options)}.{nameof(options.VaultUri)}");
        Argument.AssertNotNull(options.Credential, $"{nameof(options)}.{nameof(options.Credential)}");
        Argument.AssertNotNull(options.KeyVaultSecretNameEncoder, $"{nameof(options)}.{nameof(options.KeyVaultSecretNameEncoder)}");
        configurationBuilder.Add(new AzureKvConfigurationSource(options));

        return configurationBuilder;
    }
}
