# Aspire AKS starter (Pulumi)

A Blazor frontend and ASP.NET Core weather API with service discovery, health checks,
OpenTelemetry, and optional Azure Managed Redis output caching. Local development works
without Azure credentials. Infrastructure is provisioned with Pulumi through
[`Sheridan.Aspire.Pulumi`](https://github.com/two4suited/Sheridan.Aspire.Pulumi) instead of Bicep.

## Create and run

Install the .NET 11 SDK and the Aspire CLI, then from a checkout of this repository:

```bash
aspire new --template-path ./templates/aspire-aks-pulumi-starter --name MyAksApp --output ./MyAksApp
cd MyAksApp
aspire run
```

The generated `aspire.config.json` registers an `integrationSources` entry with the
`Sheridan.Aspire.Pulumi.*` pattern so `aspire add` offers those packages.

## Deployment model

The AppHost declares a Pulumi stack (`AddPulumiStack`) and provisions a VNet with AKS node and
Application Gateway for Containers subnets, an AKS cluster with system and workload node pools,
a gateway routing `/` to the frontend, and cert-manager with a Let's Encrypt HTTP-01 issuer.

- `aspire publish` generates the Pulumi program; `aspire deploy` runs `pulumi up`; `aspire destroy` runs `pulumi destroy`.
- Requires the Pulumi CLI (`pulumi login`), an Azure subscription, and the AGC preview feature registrations
  (`ManagedGatewayAPIPreview`, `ApplicationLoadBalancerPreview`).
- Node VM size comes from `Azure:AKS:VmSize` and the ACME server from `Parameters:acme-server` in the AppHost's `appsettings.json`.
  Set `Parameters__acme_email` to a real contact address and `Parameters__hostname` to the app's public DNS name before publishing or deploying.
- Deploying creates billable Azure resources.

## DNS and TLS

The gateway only answers for the `hostname` parameter, and Let's Encrypt only issues a certificate once that name resolves to the gateway.
These steps come from the documentation of the products involved and have not been tried on a cluster yet:

1. Deploy with the hostname you want to use, in a DNS zone you control. Use a subdomain, because the root of a zone can't have the CNAME record of step 4:

   ```bash
   export Parameters__acme_email=you@example.com
   export Parameters__hostname=app.example.com
   aspire deploy
   ```

2. Get the credentials of the cluster with `az aks get-credentials`, and create a temporary self-signed certificate. The gateway doesn't
   start while the `web-tls` secret of its HTTPS listener is missing, and cert-manager can't get a certificate before the gateway has started:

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

Let's Encrypt limits how often you can request certificates. While you try things out, set `Parameters:acme-server` to the staging server,
`https://acme-staging-v02.api.letsencrypt.org/directory`. Browsers don't trust its certificates. To switch to production, change the server back,
run `aspire deploy`, and request a new certificate with [`cmctl renew web-tls`](https://cert-manager.io/docs/reference/cmctl/). Don't delete the `web-tls` secret: the gateway needs it.

See the [Sheridan.Aspire.Pulumi Kubernetes package](https://github.com/two4suited/Sheridan.Aspire.Pulumi/tree/main/src/Sheridan.Aspire.Pulumi.Azure.Kubernetes) for details and current limitations.
