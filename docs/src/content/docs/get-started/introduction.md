---
title: Introduction
description: What Sheridan.Templates is and what every app created from it has.
---

Sheridan.Templates is a set of `dotnet new` and `aspire new` templates for [Aspire](https://aspire.dev) apps on Azure. They are based on the ones in [Azure/aspire-templates](https://github.com/Azure/aspire-templates), with one difference: Azure is provisioned with [`Sheridan.Aspire.Pulumi`](https://brianpsheridan.com/Sheridan.Aspire.Pulumi/) instead of Bicep.

Every app you create has:

- A `.slnx` solution with the app's projects, targeting .NET 11.
- An AppHost that declares a Pulumi stack and the Azure resources.
- A [GitHub Actions workflow](https://github.com/two4suited/Sheridan.Templates/blob/main/shared/.github/workflows/deploy.yml) that you start by hand to deploy it.
- An `aspire.config.json` that lets `aspire add` offer the Sheridan packages.

Go on to [create an app](/Sheridan.Templates/get-started/create-an-app/), or [browse the templates](/Sheridan.Templates/templates/).
