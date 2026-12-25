# Aspire-StarterApplication.1

A React frontend (Vite, TypeScript) and an ASP.NET Core weather API with health checks and OpenTelemetry, orchestrated by Aspire and deployed to Azure Container Apps with Pulumi through [`Sheridan.Aspire.Pulumi`](https://github.com/two4suited/Sheridan.Aspire.Pulumi).

## Prerequisites

- .NET 11 SDK
- [Aspire CLI](https://aspire.dev/get-started/install-cli/)
- [Node.js](https://nodejs.org/) 22.12 or later, with npm
- A trusted development certificate: `dotnet dev-certs https --trust`
- To deploy: the Pulumi CLI (`pulumi login`), the Azure CLI (`az login`), Docker or Podman running, an Azure subscription, and an account that can create role assignments in it

## Run

```shell
aspire run
```

Local runs need no Azure account. Aspire installs the frontend's npm packages and starts the Vite dev server, so changes to the files in `frontend` show up in the browser at once. Open the `webfrontend` resource from the dashboard.

The frontend uses TypeScript 7, which [`typescript-eslint`](https://typescript-eslint.io/) doesn't support yet. To lint, use a linter that doesn't need it, such as [Oxlint](https://oxc.rs/docs/guide/usage/linter), or set `typescript` in `frontend/package.json` back to `~6.0.3` and run `npm install`.

## How the frontend reaches the API

The page calls `/api/...` on its own origin, so there is no CORS setup and the API is not reachable from the internet:

- In local runs, the Vite dev server forwards `/api` to the API. See `frontend/vite.config.ts`.
- Deployed, the frontend is a [YARP](https://github.com/dotnet/yarp) container that serves the files built by `npm run build` and forwards `/api` to the API. See `PublishAsStaticWebsite` in the AppHost's `AppHost.cs`.

So the API's routes start with `/api`. A new path on the API outside it is not reachable from the frontend.

The deployed frontend only serves files that exist, plus `index.html` at `/`. It has no fallback to `index.html` for other paths, and `PublishAsStaticWebsite` has no option to add one. If you add client-side routing, a link to or a reload of a path such as `/about` works in local runs but answers 404 when deployed. Use hash-based URLs (`/#/about`), or serve the built files from a server of your own with that fallback.

## Deploy

```shell
aspire deploy
```

Deploying creates billable Azure resources. `aspire publish` writes the Pulumi program without deploying it (it needs no Pulumi CLI or Azure account), and `aspire destroy` removes what was deployed.

The `AppHost` project declares the resources in `AppHost.cs`: the Pulumi stack, the Container Apps environment, the API and the frontend. The frontend's image is built in Docker from `frontend`, which installs the packages in `package-lock.json`, so commit that file.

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

## Change the region

Resources are created in `eastus`. To use another region, set it on the stack in the AppHost's `AppHost.cs`, before the first deploy:

```csharp
builder.AddPulumiStack("<your stack name>").WithConfig("location", "westeurope");
```

Keep the stack name that's already there. It applies to every environment you deploy, and changing the region of a deployed app replaces its resources.

## Before production

This is a starting point, not a production setup:

- The app has no sign-in: anyone with the address can use the frontend and, through `/api`, the API.
- Aspire builds the deployed frontend on a preview image of YARP from the .NET nightly repository (`mcr.microsoft.com/dotnet/nightly/yarp`). That image runs on .NET 9, which is out of support.
- Client-side routes other than `/` answer 404 when deployed (see [above](#how-the-frontend-reaches-the-api)).
- Each service runs one replica.
- The frontend collects no browser telemetry, and only the API reports health checks, traces and metrics.
