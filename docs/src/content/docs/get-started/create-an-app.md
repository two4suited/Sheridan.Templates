---
title: Create an app
description: Prerequisites and commands to create, run and deploy an app from a template.
---

## Prerequisites

- .NET 11 SDK
- [Aspire CLI](https://aspire.dev/get-started/install-cli/)
- A trusted development certificate: `dotnet dev-certs https --trust`
- For the TypeSpec and React templates: Node.js 22.12 or later, with npm
- For local runs of templates that use containers (databases, queues, storage, Redis): Docker or Podman
- To deploy: the Pulumi CLI (`pulumi login`), the Azure CLI (`az login`), Docker or Podman, and an Azure subscription

Each template's page lists anything more.

## Create and run

Clone the repository, and create an app with the Aspire CLI, which asks for the template's options:

```shell
git clone https://github.com/two4suited/Sheridan.Templates.git
aspire new --template-path ./Sheridan.Templates/templates/aspire-azure-pulumi-starter --name MyApp --output ./MyApp
cd MyApp
aspire run
```

`aspire new` has no command-line arguments for the template options, and doesn't offer all of them. To set them on the command line, install the template and use `dotnet new`, from the folder that contains the clone:

```shell
dotnet new install ./Sheridan.Templates/templates/aspire-azure-pulumi-starter
dotnet new aspire-azure-pulumi-starter --name MyApp --output MyApp --use-redis-cache
```

## Deploy

```shell
aspire deploy
```

Deploying creates billable Azure resources. `aspire publish` writes the Pulumi program without deploying it, and `aspire destroy` removes what was deployed.
