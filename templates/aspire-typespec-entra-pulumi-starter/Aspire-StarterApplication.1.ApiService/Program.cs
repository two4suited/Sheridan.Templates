using Aspire_StarterApplication._1.ApiService.Services;
using Aspire_StarterApplication._1.Contracts;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;

var builder = WebApplication.CreateBuilder(args);

// Add service defaults & Aspire client integrations.
builder.AddServiceDefaults();

// Registers what the code generated from the TypeSpec files needs, including authentication and the
// authorization policy of each operation.
builder.Services.AddTodoApi();

// Which tokens to accept. The generated code adds a JWT bearer handler named after the spec's EntraId scheme, and
// the AppHost passes the API's app registration in the AzureAd section.
var entra = builder.Configuration.GetSection("AzureAd");
builder.Services.Configure<JwtBearerOptions>("EntraId", options =>
{
    options.Authority = $"{entra["Instance"]?.TrimEnd('/')}/{entra["TenantId"]}/v2.0";
    // The registration issues version 2 access tokens, whose audience is its client ID.
    options.TokenValidationParameters.ValidAudience = entra["ClientId"];
});

// Endpoints that the spec doesn't cover, such as ones you add here yourself, also need a signed-in user with the
// access_as_user scope. The operations in the spec have their own policies, from @useAuth.
var accessAsUser = new AuthorizationPolicyBuilder("EntraId")
    .RequireAssertion(context =>
        // API tools load the OpenAPI document, which is only served in development, without signing in.
        builder.Environment.IsDevelopment() && context.Resource is HttpContext http && http.Request.Path.StartsWithSegments("/openapi")
        // The scope claim is "scp" in the token, which ASP.NET Core may rename.
        || context.User.Claims
            .Where(claim => claim.Type is "scp" or "http://schemas.microsoft.com/identity/claims/scope")
            .Any(claim => claim.Value.Split(' ').Contains("access_as_user")))
    .Build();
builder.Services.AddAuthorization(options =>
{
    options.DefaultPolicy = accessAsUser;
    options.FallbackPolicy = accessAsUser;
});

// Add a line for the implementation of each service interface in the spec.
builder.Services.AddSingleton<ITodosService, TodosService>();

var app = builder.Build();

// Exception handling, problem details, authentication and authorization for the generated API.
app.UseTodoApi();

// The routes in the spec and, in development, the OpenAPI document at /openapi/v1.json.
app.MapTodoApi();

app.MapDefaultEndpoints();

app.Run();
