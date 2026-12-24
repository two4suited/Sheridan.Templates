# Aspire-StarterApplication.1

A Blazor frontend and ASP.NET Core weather API with service discovery, health checks,
OpenTelemetry, and optional Azure Managed Redis output caching, orchestrated by Aspire and
deployed to Azure Kubernetes Service. Local development works without Azure credentials.
Infrastructure is provisioned with Pulumi through
[`Sheridan.Aspire.Pulumi`](https://github.com/two4suited/Sheridan.Aspire.Pulumi) instead of Bicep.

## Prerequisites

- .NET 11 SDK
- [Aspire CLI](https://aspire.dev/get-started/install-cli/)
- A trusted development certificate: `dotnet dev-certs https --trust`
- If you created the app with a Redis cache: Docker or Podman running, for local runs
- To deploy: the Pulumi CLI (`pulumi login`), the Azure CLI (`az login`), `kubectl`, Docker or Podman running,
  an Azure subscription, and an account that can create role assignments in it

## Run

```bash
aspire run
```

The generated `aspire.config.json` registers an `integrationSources` entry with the
`Sheridan.Aspire.Pulumi` and `Sheridan.Aspire.Pulumi.*` patterns so `aspire add` offers those packages.

## Deployment model

The AppHost declares a Pulumi stack (`AddPulumiStack`) and provisions a VNet with AKS node and
Application Gateway for Containers subnets, an AKS cluster with system and workload node pools,
a gateway routing `/` to the frontend, and cert-manager with a Let's Encrypt HTTP-01 issuer.

- `aspire publish` generates the Pulumi program; `aspire deploy` runs `pulumi up`; `aspire destroy` runs `pulumi destroy`.
- The subscription also needs the preview features of Application Gateway for Containers and these resource providers:

  ```bash
  az feature register --namespace Microsoft.ContainerService --name ManagedGatewayAPIPreview
  az feature register --namespace Microsoft.ContainerService --name ApplicationLoadBalancerPreview
  az provider register --namespace Microsoft.ContainerService
  az provider register --namespace Microsoft.ContainerRegistry
  az provider register --namespace Microsoft.ManagedIdentity
  az provider register --namespace Microsoft.Network
  az provider register --namespace Microsoft.NetworkFunction
  az provider register --namespace Microsoft.ServiceNetworking
  az provider register --namespace Microsoft.Cache # only with the Redis cache
  ```

  Registering takes a while. `az feature show` with the same `--namespace` and `--name` says when a feature is `Registered`;
  then run the `Microsoft.ContainerService` line again.
- Node VM size comes from `Azure:AKS:VmSize` and the ACME server from `Parameters:acme-server` in the AppHost's `appsettings.json`.
  If your subscription has no quota for the default size, `Standard_D2as_v5`, set another one, for example `Standard_D2as_v4`.
  Set `Parameters__acme_email` to a real contact address and `Parameters__hostname` to the app's public DNS name before publishing or deploying.
- Deploying creates billable Azure resources.
- `aspire destroy` can fail with `timed out waiting for the condition` while Azure is still deleting Application Gateway for Containers. Wait for that to finish and run it again.

## Logs and telemetry

The deployed app keeps no logs or telemetry. There is no Log Analytics workspace, no Aspire dashboard, and traces and
metrics aren't exported. Read the logs of the running containers with `kubectl`, after
`az aks get-credentials` (step 2 of [DNS and TLS](#dns-and-tls)):

```bash
kubectl logs deployment/webfrontend-deployment
kubectl logs deployment/apiservice-deployment
```

To keep them, add monitoring of your own, such as Azure Monitor: send OpenTelemetry to it from the `ServiceDefaults`
project (the commented lines in `Extensions.cs`).

## Deploy from GitHub Actions

[`.github/workflows/deploy.yml`](.github/workflows/deploy.yml) runs `aspire deploy` when you start it from the
repository's **Actions** tab. The comments at the top of the file list what to set up first: an identity that GitHub
signs in to Azure with, a Pulumi backend, and the variables and secrets of the repository. It expects the app in the
root of the repository.

This app also needs the variables `Parameters__acme_email` and `Parameters__hostname` (see [DNS and TLS](#dns-and-tls)).

## Change the region

Resources are created in `eastus`. To use another region, set it on the stack in the AppHost's `AppHost.cs`, before the first deploy:

```csharp
builder.AddPulumiStack("<your stack name>").WithConfig("location", "westeurope");
```

Keep the stack name that's already there. It applies to every environment you deploy, and changing the region of a deployed app replaces its resources. Pick a region that has Application Gateway for Containers.

## DNS and TLS

The gateway only answers for the `hostname` parameter, and Let's Encrypt only issues a certificate once that name resolves to the gateway.
The template's authors got a trusted Let's Encrypt certificate on a real cluster on 2026-12-23 by following these steps with version 3.7.0 of the
packages, where they created the temporary certificate of step 2 by hand. Newer versions create it during the deployment, which hasn't been tried
on a cluster yet.

1. Deploy with the hostname you want to use, in a DNS zone you control. Use a subdomain, because the root of a zone can't have the CNAME record of step 4:

   ```bash
   export Parameters__acme_email=you@example.com
   export Parameters__hostname=app.example.com
   aspire deploy
   ```

2. Get the credentials of the cluster. `<stack name>` is the name in `AddPulumiStack(...)` in the AppHost's `AppHost.cs`, and `<environment>` is
   `production` unless you passed `--environment`:

   ```bash
   az aks get-credentials --resource-group <stack name>-shared-<environment> --name <stack name>-aks-<environment>
   ```

   Long names are shortened; the stack outputs `aksResourceGroup` and `aksName` hold the ones in use.

   The gateway doesn't start while the `web-tls` secret of its HTTPS listener is
   missing, so `aspire deploy` creates a temporary self-signed certificate there. If it warned that it couldn't, create one yourself:

   ```bash
   openssl req -x509 -newkey rsa:2048 -nodes -days 1 -keyout key.pem -out cert.pem -subj "/CN=bootstrap.invalid"
   kubectl create secret tls web-tls --cert=cert.pem --key=key.pem
   rm key.pem cert.pem
   ```

3. Get the gateway's address:

   ```bash
   kubectl get gateway web -o jsonpath='{.status.addresses[0].value}'
   ```

4. Create a CNAME record for the hostname that points at that address.

cert-manager then replaces the temporary certificate; `kubectl get certificate web-tls` shows when it is ready. Until then browsers warn about the certificate.

Open the app at `https://` followed by the hostname. Requests made over plain HTTP are redirected there, unless the app was created with `--no-https`.

Let's Encrypt limits how often you can request certificates. While you try things out, set `Parameters:acme-server` to the staging server,
`https://acme-staging-v02.api.letsencrypt.org/directory`. Browsers don't trust its certificates. To switch to production, change the server back,
run `aspire deploy`, and request a new certificate with [`cmctl renew web-tls`](https://cert-manager.io/docs/reference/cmctl/). Don't delete the `web-tls` secret: the gateway needs it.

See the [Sheridan.Aspire.Pulumi Kubernetes package](https://github.com/two4suited/Sheridan.Aspire.Pulumi/tree/main/src/Sheridan.Aspire.Pulumi.Azure.Kubernetes) for details and current limitations.
