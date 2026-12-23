using Microsoft.EntityFrameworkCore;

namespace Aspire_StarterApplication._1.ApiService.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Forecast> Forecasts => Set<Forecast>();

    /// <summary>Adds the sample data to an empty database. Entity Framework calls it while it applies the migrations.</summary>
    public static async Task SeedAsync(DbContext context, CancellationToken cancellationToken)
    {
        var forecasts = context.Set<Forecast>();
        if (await forecasts.AnyAsync(cancellationToken))
        {
            return;
        }

        string[] summaries = ["Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"];
        forecasts.AddRange(Enumerable.Range(1, 5).Select(index => new Forecast
        {
            Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(index)),
            TemperatureC = Random.Shared.Next(-20, 55),
            Summary = summaries[Random.Shared.Next(summaries.Length)],
        }));
        await context.SaveChangesAsync(cancellationToken);
    }
}

public class Forecast
{
    public int Id { get; set; }

    public DateOnly Date { get; set; }

    public int TemperatureC { get; set; }

    public string? Summary { get; set; }
}
