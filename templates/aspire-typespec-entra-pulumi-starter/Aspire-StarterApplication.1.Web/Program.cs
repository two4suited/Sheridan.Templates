using System.ClientModel.Primitives;
using ClientNamespaceRoot.Client;
using Aspire_StarterApplication._1.Web;
using Aspire_StarterApplication._1.Web.Components;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Identity.Web;

var builder = WebApplication.CreateBuilder(args);

// Add service defaults & Aspire client integrations.
builder.AddServiceDefaults();

// Sign users in with Microsoft Entra ID and acquire access tokens to call the API service.
// The AppHost provides the AzureAd section and the API's scopes from the frontend's Entra ID app registration.
builder.Services.AddAuthentication(OpenIdConnectDefaults.AuthenticationScheme)
    .AddMicrosoftIdentityWebApp(builder.Configuration)
    .EnableTokenAcquisitionToCallDownstreamApi([$"{builder.Configuration["AzureAd:ClientId"]}/.default"])
    .AddInMemoryTokenCaches();

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<BlazorAuthenticationChallengeHandler>();

builder.Services.AddAuthorization(options =>
{
    // By default, all incoming requests will be authorized according to the default policy.
    options.FallbackPolicy = options.DefaultPolicy;
});

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// The client generated from the TypeSpec files, sending its requests through HttpClientFactory
// so that service discovery, resilience and telemetry apply. It gets the signed-in user's token.
builder.Services.AddHttpClient("apiservice");

var apiScopes = builder.Configuration.GetSection("DownstreamApis:apiservice-entra").GetSection("Scopes").Get<string[]>() ?? [];
builder.Services.AddScoped(services => ActivatorUtilities.CreateInstance<SignedInUserTokenProvider>(services, [apiScopes]));

builder.Services.AddScoped(services =>
{
    // The client only sends a token over HTTPS, so there is no "https+http://" fallback here.
    var endpoint = new Uri("https://apiservice");
    var options = new TodoApiClientOptions
    {
        Transport = new HttpClientPipelineTransport(services.GetRequiredService<IHttpClientFactory>().CreateClient("apiservice")),
        // The resilience handler from the service defaults retries.
        RetryPolicy = new ClientRetryPolicy(maxRetries: 0),
    };
    return new TodoApiClient(endpoint, services.GetRequiredService<SignedInUserTokenProvider>(), options).GetTodosClient();
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.UseAntiforgery();

// Static assets (CSS, JS, images) don't need to be protected and are required to render pages
// such as the error page for signed-out users.
app.MapStaticAssets()
    .AllowAnonymous();

app.MapRazorComponents<global::Aspire_StarterApplication._1.Web.Components.App>()
    .AddInteractiveServerRenderMode();

app.MapGroup("/authentication").MapLoginAndLogout();

app.MapDefaultEndpoints();

app.Run();
