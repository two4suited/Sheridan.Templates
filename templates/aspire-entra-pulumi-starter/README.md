# Aspire-StarterApplication.1

A Blazor frontend that signs users in with Microsoft Entra ID and calls an ASP.NET Core API on their behalf, orchestrated by Aspire and deployed to Azure Container Apps with Pulumi.

## Prerequisites

- .NET 11 SDK
- [Aspire CLI](https://aspire.dev/get-started/install-cli/)
- A trusted development certificate: `dotnet dev-certs https --trust`
- To deploy: the Pulumi CLI (`pulumi login`), the Azure CLI (`az login`), Docker or Podman running, an Azure subscription, and an account that can create role assignments in it and app registrations in its Entra ID tenant

## Run

```shell
aspire run
```

The app starts without any setup, but every page of the frontend redirects to a Microsoft sign-in page that can't work until you follow [Sign in locally](#sign-in-locally).

## Deploy

```shell
aspire deploy
```

Pulumi creates two app registrations with the rest of the infrastructure:

- `apiservice-entra` for the API, which exposes the `access_as_user` scope.
- `webfrontend-entra` for the frontend, with the redirect URIs of the deployed frontend and of `https://localhost` (and its `.dev.localhost` address, if the app was created with `--localhost-tld`). The deployed frontend proves its identity with the `webfrontend-identity` managed identity, so there is no client secret. Only the frontend's container app has that identity, so the API and apps you add later can't get tokens as the frontend.

The API only accepts tokens with the `access_as_user` scope. It answers `401 Unauthorized` without a valid token, and `403 Forbidden` when the scope is missing. To require another scope on an endpoint, give the endpoint its own policy in the API's `Program.cs`:

```csharp
app.MapGet("/reports", GetReports)
    .RequireAuthorization(policy => policy.RequireAuthenticatedUser().RequireScope("reports.read"));
```

That policy replaces the default one, so the endpoint no longer requires `access_as_user`. `.RequireScope(...)` or `[RequiredScope]` on the endpoint alone is not enforced here.

Each user is asked to consent to `access_as_user` and Microsoft Graph's `User.Read` the first time they sign in, unless an administrator grants consent for the whole tenant on the frontend's registration. If your tenant doesn't allow users to consent, an administrator has to do that.

Entra ID can refuse a delete for a moment, so `aspire destroy` tries again by itself when it recognizes the error. If it still fails, run it again.

### Open the deployed app

`<stack name>` below is the name in `AddPulumiStack(...)` in the AppHost's `AppHost.cs`, and `<environment>` is the one you deployed to, `production` unless you passed `--environment`. This prints the frontend's host name:

```shell
az containerapp show --name webfrontend --resource-group <stack name>-shared-<environment> --query properties.configuration.ingress.fqdn --output tsv
```

Open it with `https://`. The Container Apps environment also has an Aspire dashboard with the logs, traces and metrics of the app; you find the link on the environment in the [Azure portal](https://portal.azure.com).

## Deploy from GitHub Actions

[`.github/workflows/deploy.yml`](.github/workflows/deploy.yml) runs `aspire deploy` when you start it from the
repository's **Actions** tab. The comments at the top of the file list what to set up first: an identity that GitHub
signs in to Azure with, a Pulumi backend, and the variables and secrets of the repository. It expects the app in the
root of the repository.

This app creates Entra app registrations, so the identity also needs the Microsoft Graph permission named there.

## Change the region

Resources are created in `eastus`. To use another region, set it on the stack in the AppHost's `AppHost.cs`, before the first deploy:

```csharp
builder.AddPulumiStack("<your stack name>").WithConfig("location", "westeurope");
```

Keep the stack name that's already there. It applies to every environment you deploy, and changing the region of a deployed app replaces its resources.

## Sign in locally

Local runs use the app registrations that a deployment created, so deploy once first, preferably to an environment for development: `aspire deploy --environment dev`. The IDs are the Pulumi stack outputs `apiserviceEntraTenantId`, `apiserviceEntraClientId` and `webfrontendEntraClientId` (`pulumi stack output --stack <stack name>`; `pulumi stack ls --all` lists the stacks); you also find them under **App registrations** in the [Microsoft Entra admin center](https://entra.microsoft.com).

1. Create a client secret for the frontend, because a development machine has no managed identity. Use the Azure CLI, or **Certificates & secrets** in the admin center:

   ```shell
   az ad app credential reset --id <frontend client ID> --append --display-name local --query password --output tsv
   ```

2. Add the IDs and the secret to the user secrets of the AppHost, which passes them to the services:

   ```shell
   cd Aspire-StarterApplication.1.AppHost
   dotnet user-secrets set Entra:apiservice-entra:TenantId <tenant ID>
   dotnet user-secrets set Entra:apiservice-entra:ClientId <API client ID>
   dotnet user-secrets set Entra:webfrontend-entra:TenantId <tenant ID>
   dotnet user-secrets set Entra:webfrontend-entra:ClientId <frontend client ID>
   dotnet user-secrets set Entra:webfrontend-entra:ClientSecret <client secret>
   ```

3. Start the app again with `aspire run` and open the frontend at one of its `https` addresses. The registered ones are `https://localhost` and, if the app was created with `--localhost-tld`, the `.dev.localhost` address.

These values replace the placeholders in each service's `appsettings.Development.json`, so leave those files as they are.

The deployed frontend doesn't use the client secret, but whoever has it can act as that frontend's registration. Keep it out of source control, and delete it from the registration when you no longer need it. It expires after a year by default; `--end-date` makes that shorter.
