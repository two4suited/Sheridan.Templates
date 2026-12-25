using Aspire_StarterApplication._1.ApiService.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add service defaults & Aspire client integrations.
builder.AddServiceDefaults();

// The secrets of the "app-secrets" Key Vault of the AppHost become settings. The AppHost declares the vault only when
// publishing, so local runs have none.
if (!string.IsNullOrEmpty(builder.Configuration.GetConnectionString("app-secrets")))
{
    builder.Configuration.AddAzureKeyVaultSecrets("app-secrets");
}

// The "appdb" database of the AppHost.
builder.AddAzureNpgsqlDbContext<AppDbContext>("appdb", configureDbContextOptions: options =>
    options.UseAsyncSeeding((context, _, cancellationToken) => AppDbContext.SeedAsync(context, cancellationToken)));

// Add services to the container.
builder.Services.AddProblemDetails();

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// Applies new migrations before the API takes requests. Entity Framework locks the database while it does,
// so replicas that start at the same time don't get in each other's way.
using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

// Configure the HTTP request pipeline.
app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapGet("/", () => "API service is running. Navigate to /weatherforecast to see sample data.");

app.MapGet("/weatherforecast", async (AppDbContext db, CancellationToken cancellationToken) =>
    await db.Forecasts
        .OrderBy(f => f.Date)
        .ThenBy(f => f.Id)
        .Take(10)
        .Select(f => new WeatherForecast(f.Date, f.TemperatureC, f.Summary))
        .ToArrayAsync(cancellationToken))
.WithName("GetWeatherForecast");

// The API is only reachable from inside the app. Require authentication before you expose it.
app.MapPost("/weatherforecast", async (WeatherForecast forecast, AppDbContext db, CancellationToken cancellationToken) =>
{
    db.Forecasts.Add(new global::Aspire_StarterApplication._1.ApiService.Data.Forecast { Date = forecast.Date, TemperatureC = forecast.TemperatureC, Summary = forecast.Summary });
    await db.SaveChangesAsync(cancellationToken);
    return TypedResults.Created("/weatherforecast", forecast);
})
.WithName("AddWeatherForecast");

app.MapDefaultEndpoints();

app.Run();

record WeatherForecast(DateOnly Date, int TemperatureC, string? Summary)
{
    public int TemperatureF => 32 + (int)(TemperatureC / 0.5556);
}
