import "@azure-tools/typespec-client-generator-core";

using Azure.ClientGenerator.Core;

// The namespace of the generated C# client.
@@clientNamespace(TodoApi, "ClientNamespaceRoot.Client", "csharp");
