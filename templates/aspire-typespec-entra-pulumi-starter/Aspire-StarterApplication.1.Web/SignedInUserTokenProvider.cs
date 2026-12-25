using System.ClientModel;
using System.ClientModel.Primitives;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Identity.Web;

namespace Aspire_StarterApplication._1.Web;

/// <summary>
/// Gives the generated client an access token for the signed-in user. Register it as scoped, like the client that uses
/// it, so that one user's requests never carry another's token. Microsoft.Identity.Web caches the tokens.
/// </summary>
public sealed class SignedInUserTokenProvider(
    ITokenAcquisition tokens, AuthenticationStateProvider authentication, string[] scopes) : AuthenticationTokenProvider
{
    public override async ValueTask<AuthenticationToken> GetTokenAsync(GetTokenOptions options, CancellationToken cancellationToken)
    {
        // The user comes from Blazor, because interactive components have no HTTP request to read it from.
        // It is read on each call and not kept, so there is no change to subscribe to (BL0013).
#pragma warning disable BL0013
        var user = (await authentication.GetAuthenticationStateAsync()).User;
#pragma warning restore BL0013
        // The scopes are those of the API's app registration, which start with its Application ID URI, and not the
        // short names in the spec that the client passes in `options`.
        var result = await tokens.GetAuthenticationResultForUserAsync(
            scopes, user: user, tokenAcquisitionOptions: new TokenAcquisitionOptions { CancellationToken = cancellationToken });
        return new AuthenticationToken(result.AccessToken, "Bearer", result.ExpiresOn);
    }

    public override AuthenticationToken GetToken(GetTokenOptions options, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Call the API's asynchronous methods.");

    public override GetTokenOptions CreateTokenOptions(IReadOnlyDictionary<string, object> properties) => new(properties);
}
