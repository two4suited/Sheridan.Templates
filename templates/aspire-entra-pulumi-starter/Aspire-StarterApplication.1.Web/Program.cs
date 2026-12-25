using Aspire_StarterApplication._1.Web;
using Aspire_StarterApplication._1.Web.Components;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Identity.Web;

var builder = WebApplication.CreateBuilder(args);

// Add service defaults & Aspire client integrations.
builder.AddServiceDefaults();

var apiScopes = builder.Configuration.GetSection("DownstreamApis:apiservice-entra").GetSection("Scopes").Get<string[]>() ?? [];
// Signing in asks for the API's ".default" scope. It returns a token for the API, and the first time asks the user to
// consent to every permission on the frontend's app registration, Microsoft Graph's included.
string[] signInScopes = [.. apiScopes.Select(scope => scope[..scope.LastIndexOf('/')] + "/.default").Distinct()];

// Sign users in with Microsoft Entra ID and acquire access tokens to call the API service.
// The AppHost provides the AzureAd section and the API's scopes from the frontend's Entra ID app registration.
builder.Services.AddAuthentication(OpenIdConnectDefaults.AuthenticationScheme)
    .AddMicrosoftIdentityWebApp(builder.Configuration)
    .EnableTokenAcquisitionToCallDownstreamApi(signInScopes)
    .AddMicrosoftGraph(builder.Configuration.GetSection(UserPhotoEndpoints.GraphConfigurationSection))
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

builder.Services.AddHttpClient<WeatherApiClient>(client =>
    {
        // This URL uses "https+http://" to indicate HTTPS is preferred over HTTP.
        // Learn more about service discovery scheme resolution at https://aka.ms/dotnet/sdschemes.
        client.BaseAddress = new("https+http://apiservice");
    })
    // Attaches an access token for the signed-in user, with the API's scopes, to each request.
    .AddMicrosoftIdentityMessageHandler(builder.Configuration.GetSection("DownstreamApis:apiservice-entra"));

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

app.MapUserPhoto();
app.MapGroup("/authentication").MapLoginAndLogout();

app.MapDefaultEndpoints();

app.Run();
