using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Aspire_StarterApplication._1.Tests;

#if (TestFx == "MSTest")
[TestClass]
#endif
public class WebTests
{
    // The first run downloads the images of the Service Bus emulator and its SQL Server.
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(5);

#if (TestFx == "MSTest")
    [TestMethod]
#elif (TestFx == "NUnit")
    [Test]
#elif (TestFx == "xUnit.net")
    [Fact]
#endif
    public async Task GetWebResourceRootReturnsOkStatusCode()
    {
        // Arrange
#if (TestFx == "MSTest")
        var cancellationToken = new CancellationTokenSource(DefaultTimeout).Token;
#elif (TestFx == "NUnit")
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
#elif (XUnitVersion == "v2")
        var cancellationToken = new CancellationTokenSource(DefaultTimeout).Token;
#else // XunitVersion v3 or v3mtp
        var cancellationToken = TestContext.Current.CancellationToken;
#endif

        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.GeneratedClassNamePrefix_AppHost>(cancellationToken);
        appHost.Services.AddLogging(logging =>
        {
            logging.SetMinimumLevel(LogLevel.Debug);
            // Override the logging filters from the app's configuration
            logging.AddFilter(appHost.Environment.ApplicationName, LogLevel.Debug);
            logging.AddFilter("Aspire.", LogLevel.Debug);
#if (TestFx == "xUnit.net")
            // To output logs to the xUnit.net ITestOutputHelper, consider adding a package from https://www.nuget.org/packages?q=xunit+logging
#endif
        });
        appHost.Services.ConfigureHttpClientDefaults(clientBuilder =>
        {
            clientBuilder.AddStandardResilienceHandler();
        });

        await using var app = await appHost.BuildAsync(cancellationToken).WaitAsync(DefaultTimeout, cancellationToken);
        await app.StartAsync(cancellationToken).WaitAsync(DefaultTimeout, cancellationToken);

        // Act
        var httpClient = app.CreateHttpClient("webfrontend");
        await app.ResourceNotifications.WaitForResourceHealthyAsync("webfrontend", cancellationToken).WaitAsync(DefaultTimeout, cancellationToken);
        var response = await httpClient.GetAsync("/", cancellationToken);

        // Assert
#if (TestFx == "MSTest")
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
#elif (TestFx == "NUnit")
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
#elif (TestFx == "xUnit.net")
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
#endif
    }

#if (TestFx == "MSTest")
    [TestMethod]
#elif (TestFx == "NUnit")
    [Test]
#elif (TestFx == "xUnit.net")
    [Fact]
#endif
    public async Task OrderSentToTheApiIsProcessedByTheWorker()
    {
        // Arrange
#if (TestFx == "MSTest")
        var cancellationToken = new CancellationTokenSource(DefaultTimeout).Token;
#elif (TestFx == "NUnit")
        var cancellationToken = TestContext.CurrentContext.CancellationToken;
#elif (XUnitVersion == "v2")
        var cancellationToken = new CancellationTokenSource(DefaultTimeout).Token;
#else // XunitVersion v3 or v3mtp
        var cancellationToken = TestContext.Current.CancellationToken;
#endif

        var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.GeneratedClassNamePrefix_AppHost>(cancellationToken);
        await using var app = await appHost.BuildAsync(cancellationToken).WaitAsync(DefaultTimeout, cancellationToken);
        await app.StartAsync(cancellationToken).WaitAsync(DefaultTimeout, cancellationToken);
        await app.ResourceNotifications.WaitForResourceHealthyAsync("apiservice", cancellationToken).WaitAsync(DefaultTimeout, cancellationToken);
        var httpClient = app.CreateHttpClient("apiservice");

        // Act: the API queues the order, and reports it as processed once the worker has answered.
        var item = Guid.NewGuid().ToString();
        var accepted = await httpClient.PostAsJsonAsync("/orders", new { item }, cancellationToken);
#if (TestFx == "MSTest")
        Assert.AreEqual(HttpStatusCode.Accepted, accepted.StatusCode);
#elif (TestFx == "NUnit")
        Assert.That(accepted.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
#elif (TestFx == "xUnit.net")
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
#endif
        var status = "";
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        while (status != "Processed" && stopwatch.Elapsed < TimeSpan.FromMinutes(1))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
            var orders = await httpClient.GetFromJsonAsync<JsonElement>("/orders", cancellationToken);
            status = orders.EnumerateArray().Single(o => o.GetProperty("item").GetString() == item).GetProperty("status").GetString();
        }

        // Assert
#if (TestFx == "MSTest")
        Assert.AreEqual("Processed", status);
#elif (TestFx == "NUnit")
        Assert.That(status, Is.EqualTo("Processed"));
#elif (TestFx == "xUnit.net")
        Assert.Equal("Processed", status);
#endif
    }
}
