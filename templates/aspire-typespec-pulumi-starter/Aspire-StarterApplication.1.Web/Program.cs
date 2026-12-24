using System.ClientModel.Primitives;
using ClientNamespaceRoot.Client;
using Aspire_StarterApplication._1.Web.Components;

var builder = WebApplication.CreateBuilder(args);

// Add service defaults & Aspire client integrations.
builder.AddServiceDefaults();

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// The client generated from the TypeSpec files, sending its requests through HttpClientFactory
// so that service discovery, resilience and telemetry apply.
builder.Services.AddHttpClient("apiservice")
    .AddTypedClient(httpClient =>
    {
#if (HasHttpsProfile)
        // This URL uses "https+http://" to indicate HTTPS is preferred over HTTP.
        // Learn more about service discovery scheme resolution at https://aka.ms/dotnet/sdschemes.
        var endpoint = new Uri("https+http://apiservice");
#else
        var endpoint = new Uri("http://apiservice");
#endif
        var options = new TodoApiClientOptions
        {
            Transport = new HttpClientPipelineTransport(httpClient),
            // The resilience handler from the service defaults retries.
            RetryPolicy = new ClientRetryPolicy(maxRetries: 0),
        };
        return new TodoApiClient(endpoint, options).GetTodosClient();
    });

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
#if (HasHttpsProfile)
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
#endif
}

#if (HasHttpsProfile)
app.UseHttpsRedirection();

#endif
app.UseAntiforgery();

app.MapStaticAssets();

app.MapRazorComponents<global::Aspire_StarterApplication._1.Web.Components.App>()
    .AddInteractiveServerRenderMode();

app.MapDefaultEndpoints();

app.Run();
