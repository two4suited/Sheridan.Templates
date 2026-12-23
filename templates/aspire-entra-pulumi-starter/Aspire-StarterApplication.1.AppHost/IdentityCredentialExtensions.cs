using Sheridan.Aspire.Pulumi.Azure;
using Sheridan.Aspire.Pulumi.Azure.Base;

internal static class IdentityCredentialExtensions
{
    /// <summary>
    /// Attaches <paramref name="identity"/> to the deployed container app and tells Microsoft.Identity.Web to sign in to
    /// Microsoft Entra ID with it, instead of with a client secret.
    /// </summary>
    public static IResourceBuilder<T> WithPulumiIdentityCredential<T>(
        this IResourceBuilder<T> builder, IResourceBuilder<PulumiAzureUserAssignedIdentityResource> identity)
        where T : IResourceWithEnvironment
    {
        // The identity's ID and client ID are only known to Pulumi, so they go into the container app it creates.
        var name = identity.Resource.Id;
        return builder.WithAnnotation(new PulumiContainerAppCustomizationAnnotation(app =>
        {
            var properties = (Dictionary<string, object?>)app["properties"]!;

            var appIdentity = (Dictionary<string, object?>)properties["identity"]!;
            ((List<object?>)appIdentity["userAssignedIdentities"]!).Add($"${{{name}.id}}");

            var template = (Dictionary<string, object?>)properties["template"]!;
            var container = (Dictionary<string, object?>)((List<object?>)template["containers"]!)[0]!;
            var environment = (List<object?>)container["env"]!;
            environment.Add(new Dictionary<string, object?>
            {
                ["name"] = "AzureAd__ClientCredentials__0__SourceType",
                ["value"] = "SignedAssertionFromManagedIdentity",
            });
            environment.Add(new Dictionary<string, object?>
            {
                ["name"] = "AzureAd__ClientCredentials__0__ManagedIdentityClientId",
                ["value"] = $"${{{name}.clientId}}",
            });
        }));
    }
}
