# Aspire-StarterApplication.1

A Blazor frontend and an ASP.NET Core API described with [TypeSpec](https://typespec.io), orchestrated by Aspire and deployed to Azure Container Apps with Pulumi.

## Prerequisites

- .NET 11 SDK
- Node.js 22 or later, with npm
- [Aspire CLI](https://aspire.dev/get-started/install-cli/)
- A trusted development certificate: `dotnet dev-certs https --trust`
- To publish or deploy: the Pulumi CLI

## Run

```shell
aspire run
```

The first build installs the npm packages, so it needs access to the npm registry.

## Projects

| Project | Contents |
|---|---|
| `Spec` | The TypeSpec files. Building it generates the C# into `Contracts` and `Client` |
| `Contracts` | The generated server code: models, service interfaces, routes, validation |
| `ApiService` | The API host and your implementation of the service interfaces |
| `Client` | The generated C# client |
| `Web` | The Blazor frontend, which uses the client |
| `AppHost` | Aspire orchestration and the Pulumi resources |
| `ServiceDefaults` | Shared telemetry, health checks, resilience and service discovery |

## Change the API

1. Edit `Aspire-StarterApplication.1.Spec/main.tsp`.
2. Run `aspire run`, or `dotnet build` on the solution or a project. The code is regenerated when the TypeSpec files change; it is not committed. Do not add files to `Contracts` or `Client`: Git ignores everything there but the project file.
3. Fix what no longer compiles. A new operation adds a method to its service interface, which you implement in `ApiService/Services`. A new interface also needs a registration in `ApiService/Program.cs`.

An editor shows the new types after the build.

## Generators

- Server: [Sheridan.Typespec.Aspnet](https://brianpsheridan.com/Sheridan.Typespec.Aspnet/). Set `style` in `Spec/tspconfig.yaml` to `minimal` or `controllers`.
- Client: [`@typespec/http-client-csharp`](https://www.npmjs.com/package/@typespec/http-client-csharp), which is a prerelease. Its types are in the namespace `ClientNamespaceRoot.Client`, set in `Spec/client.tsp`.

Versions are pinned in `Spec/package.json` and `Spec/package-lock.json`. If you update the client generator, you may also need a newer `System.ClientModel` package in `Client`.

## Before production

The sample API allows anonymous calls (`@useAuth(NoAuth)`) and keeps its data in memory, which is lost on restart and not shared between replicas.
