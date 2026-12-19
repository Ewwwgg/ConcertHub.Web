using Azure;
using Azure.Extensions.AspNetCore.Configuration.Secrets;
using Azure.Identity;
using Azure.Security.KeyVault.Secrets;

namespace ConcertHub.Web.Cloud;

public static class CloudConfiguration
{
    public static void AddConcertHubKeyVault(this ConfigurationManager configuration)
    {
        if (!configuration.GetValue<bool>("KeyVault:Enabled"))
            return;

        if (!Uri.TryCreate(configuration["KeyVault:VaultUri"], UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !uri.IsDefaultPort
            || uri.UserInfo.Length != 0
            || uri.AbsolutePath != "/"
            || uri.Query.Length != 0
            || uri.Fragment.Length != 0
            || !uri.IdnHost.EndsWith(".vault.azure.net", StringComparison.OrdinalIgnoreCase)
            || uri.IdnHost.Count(c => c == '.') != 3)
            throw new InvalidOperationException("Key Vault requires a valid Azure public-cloud HTTPS vault URI.");

        // In cloud mode only the vault may populate these keys. A missing vault
        // entry must not reveal a lower-priority app setting or local secret.
        configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ApplicationInsights:ConnectionString"] = null,
            ["PaymentSettings:ApiSecretToken"] = null
        });

        try
        {
            var options = new SecretClientOptions();
            options.Diagnostics.IsLoggingContentEnabled = false;
            var client = new SecretClient(uri, new ManagedIdentityCredential(ManagedIdentityId.SystemAssigned), options);
            configuration.AddAzureKeyVault(client, new AzureKeyVaultConfigurationOptions
            {
                Manager = new ConcertHubSecretManager()
            });
        }
        catch (Exception ex) when (ex is RequestFailedException or AuthenticationFailedException)
        {
            // Do not log SDK response content or retain it as an inner exception.
            throw new InvalidOperationException(
                "Could not initialize Azure Key Vault. Check Managed Identity, vault role, and network access.");
        }
    }

    private sealed class ConcertHubSecretManager : KeyVaultSecretManager
    {
        // Base GetKey converts the double hyphen into the IConfiguration ':' separator.
        public override bool Load(SecretProperties secret)
            => secret.Enabled is not false
                && (string.Equals(secret.Name, "ApplicationInsights--ConnectionString", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(secret.Name, "PaymentSettings--ApiSecretToken", StringComparison.OrdinalIgnoreCase));
    }
}
