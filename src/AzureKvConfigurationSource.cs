using Microsoft.Extensions.Configuration;

namespace AspNetCore.Azure.Configuration.KvSecrets
{
    /// <summary>
    /// An <see cref="IConfigurationSource"/> that supplies configuration values from Azure Key Vault secrets.
    /// </summary>
    public class AzureKvConfigurationSource : IConfigurationSource
    {
        private readonly AzureKvConfigurationOptions _options;

        /// <summary>
        /// Initializes a new instance of the <see cref="AzureKvConfigurationSource"/> class.
        /// </summary>
        /// <param name="options">The <see cref="AzureKvConfigurationOptions"/> used to connect to and read from the Key Vault.</param>
        public AzureKvConfigurationSource(AzureKvConfigurationOptions options)
        {
            _options = options;
        }

        /// <summary>
        /// Builds the <see cref="AzureKvConfigurationProvider"/> for this source.
        /// </summary>
        /// <param name="builder">The <see cref="IConfigurationBuilder"/> building the configuration; it is not used.</param>
        /// <returns>A new <see cref="AzureKvConfigurationProvider"/> configured with this source's options.</returns>
        public IConfigurationProvider Build(IConfigurationBuilder builder)
        {
            return new AzureKvConfigurationProvider(_options);
        }
    }
}