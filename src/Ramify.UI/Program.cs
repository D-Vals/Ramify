#nullable enable

using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Ramify.Application.Interfaces;
using Ramify.Application.Services;
using Ramify.Infrastructure.Programs;
using Ramify.UI.Middleware;
using Ramify.UI.Validation;

[assembly: InternalsVisibleTo("Ramify.Integration.Tests")]

await using var app = SimulationWebHost.Build(WebApplication.CreateBuilder(args));
await SavedProgramStorage.MigrateAsync(app.Services);
await app.RunAsync();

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
        ConfigureSavedPrograms(builder);
        ConfigureControllers(builder.Services);

        WebApplication app = builder.Build();
        app.UseWhen(context => context.Request.Path.StartsWithSegments("/api/simulations") ||
            context.Request.Path.StartsWithSegments("/api/saved-programs"),
            api => api.Use(DisableCaching));
        app.Use(ApplyContentSecurityPolicy);
        app.UseMiddleware<GlobalExceptionMiddleware>();
        app.UseMiddleware<LocalAccessMiddleware>();
        app.UseRouting();
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapControllers();
        return app;
    }

    private static void ConfigureSavedPrograms(WebApplicationBuilder builder)
    {
        string webRoot = builder.Environment.WebRootPath ?? Path.Combine(builder.Environment.ContentRootPath, "wwwroot");
        SavedProgramStorage.Register(builder.Services, builder.Configuration["SavedPrograms:Path"], webRoot);
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddScoped<SavedProgramService>();
    }

    private static Task ApplyContentSecurityPolicy(HttpContext context, RequestDelegate next)
    {
        context.Response.Headers.ContentSecurityPolicy = "default-src 'self'; script-src 'self'; style-src 'self'; " +
            "img-src 'self' data:; connect-src 'self'; object-src 'none'; base-uri 'none'; form-action 'self';";
        return next(context);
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
