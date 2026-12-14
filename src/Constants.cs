namespace AspNetCore.Azure.Configuration.KvSecrets
{
    /// <summary>
    /// Provides resource identifiers (token audiences) of Azure services.
    /// </summary>
    public class Constants
    {
        /// <summary>
        /// The resource identifier for Azure Key Vault.
        /// </summary>
        public const string KeyVaultResourceId = "https://vault.azure.net/";

        /// <summary>
        /// The resource identifier for the Azure Active Directory Graph (now Microsoft Entra ID) API.
        /// </summary>
        public const string GraphResourceId = "https://graph.windows.net/";

        /// <summary>
        /// The resource identifier for Azure Resource Manager.
        /// </summary>
        public const string ArmResourceId = "https://management.azure.com/";

        /// <summary>
        /// The resource identifier for Azure SQL Database.
        /// </summary>
        public const string SqlAzureResourceId = "https://database.windows.net/";

        /// <summary>
        /// The resource identifier for Azure Data Lake.
        /// </summary>
        public const string DataLakeResourceId = "https://datalake.azure.net/";
    }
}
