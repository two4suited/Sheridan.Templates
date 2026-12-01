using Aspire_StarterApplication._1.ApiService.Services;
using Aspire_StarterApplication._1.Contracts;

var builder = WebApplication.CreateBuilder(args);

// Add service defaults & Aspire client integrations.
builder.AddServiceDefaults();

// Registers what the code generated from the TypeSpec files needs.
builder.Services.AddTodoApi();

// Add a line for the implementation of each service interface in the spec.
builder.Services.AddSingleton<ITodosService, TodosService>();

var app = builder.Build();

// Exception handling and problem details for the generated API.
app.UseTodoApi();

// The routes in the spec and, in development, the OpenAPI document at /openapi/v1.json.
app.MapTodoApi();

app.MapDefaultEndpoints();

app.Run();
