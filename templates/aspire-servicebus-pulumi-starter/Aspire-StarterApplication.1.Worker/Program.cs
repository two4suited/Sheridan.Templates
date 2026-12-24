using Aspire_StarterApplication._1.Worker;
using Azure.Messaging.ServiceBus;

var builder = Host.CreateApplicationBuilder(args);

// Add service defaults & Aspire client integrations.
builder.AddServiceDefaults();
builder.AddAzureServiceBusClient("messaging");

builder.Services.AddHostedService<OrderWorker>();

builder.Build().Run();
