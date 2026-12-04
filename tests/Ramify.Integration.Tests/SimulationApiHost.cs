#nullable enable

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using Ramify.UI.Controllers;

namespace Ramify.Integration.Tests;

internal sealed class SimulationApiHost(WebApplication app) : IAsyncDisposable
{
    public WebApplication App { get; } = app;
    public HttpClient Client { get; } = new(new SocketsHttpHandler { UseProxy = false })
    {
        BaseAddress = new Uri(app.Urls.Single()),
        Timeout = TimeSpan.FromSeconds(20)
    };

    public static async Task<SimulationApiHost> StartAsync(
        Action<WebApplicationBuilder>? configure = null, string? webRoot = null, string environment = "Development")
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(SimulationsController).Assembly.GetName().Name,
            EnvironmentName = environment,
            WebRootPath = webRoot
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        configure?.Invoke(builder);
        WebApplication app = SimulationWebHost.Build(builder);
        try
        {
            await app.StartAsync();
            return new SimulationApiHost(app);
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await App.StopAsync();
        await App.DisposeAsync();
    }
}
