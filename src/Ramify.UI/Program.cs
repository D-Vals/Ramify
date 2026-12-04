#nullable enable

using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Ramify.Application.Interfaces;
using Ramify.Application.Services;
using Ramify.UI.Middleware;
using Ramify.UI.Validation;

[assembly: InternalsVisibleTo("Ramify.Integration.Tests")]

SimulationWebHost.Build(WebApplication.CreateBuilder(args)).Run();

internal static class SimulationWebHost
{
    internal static WebApplication Build(WebApplicationBuilder builder)
    {
        if (string.IsNullOrWhiteSpace(builder.Configuration["urls"]))
        {
            builder.WebHost.UseUrls("http://localhost:5075");
        }

        builder.Services.TryAddSingleton<IConfigurableSimulationSessionManager, SimulationSessionManager>();
        builder.Services.TryAddSingleton<ISimulationSessionManager>(services =>
            services.GetRequiredService<IConfigurableSimulationSessionManager>());
        ConfigureControllers(builder.Services);

        WebApplication app = builder.Build();
        app.UseWhen(context => context.Request.Path.StartsWithSegments("/api/simulations"),
            api => api.Use(DisableCaching));
        app.UseMiddleware<GlobalExceptionMiddleware>();
        app.UseMiddleware<LocalAccessMiddleware>();
        app.UseRouting();
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapControllers();
        return app;
    }

    private static void ConfigureControllers(IServiceCollection services)
    {
        services.AddSingleton<SimulationMutationFilter>();
        services.AddControllers(options =>
        {
            options.Filters.Add<InvalidRequestFilter>(int.MinValue);
            options.Filters.AddService<SimulationMutationFilter>();
        }).AddJsonOptions(options =>
        {
            options.JsonSerializerOptions.RespectRequiredConstructorParameters = true;
            options.JsonSerializerOptions.NumberHandling = JsonNumberHandling.Strict;
        });
    }

    private static Task DisableCaching(HttpContext context, RequestDelegate next)
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Task.CompletedTask;
        });
        return next(context);
    }
}
