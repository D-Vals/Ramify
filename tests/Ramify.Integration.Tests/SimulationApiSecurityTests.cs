#nullable enable

using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Ramify.Application.Interfaces;
using Ramify.UI.Middleware;

namespace Ramify.Integration.Tests;

public class SimulationApiSecurityTests
{
    private const string Route = "/api/simulations";

    [Fact]
    public async Task UnexpectedExceptionsAreLoggedAndSanitizedEvenInDevelopment()
    {
        using var logs = new ExceptionLog();
        await using var host = await SimulationApiHost.StartAsync(builder =>
        {
            builder.Services.AddSingleton<ISimulationSessionManager, FaultingSessionManager>();
            builder.Logging.AddProvider(logs);
        });

        using var response = await host.Client.GetAsync(Route + "/" + Guid.NewGuid());

        await SimulationApiTests.AssertErrorAsync(response, HttpStatusCode.InternalServerError, "INTERNAL_ERROR");
        Assert.Equal(FaultingSessionManager.InternalDetail, Assert.Single(logs.Errors).Message);
    }

    [Fact]
    public async Task ForeignHostAndCrossOriginRequestsAreRejected()
    {
        await using var host = await SimulationApiHost.StartAsync();
        using var foreignHost = new HttpRequestMessage(HttpMethod.Post, Route);
        foreignHost.Headers.Host = "example.test";
        using var hostResponse = await host.Client.SendAsync(foreignHost);
        await SimulationApiTests.AssertErrorAsync(hostResponse, HttpStatusCode.BadRequest, "INVALID_REQUEST");

        using var foreignOrigin = new HttpRequestMessage(HttpMethod.Post, Route);
        foreignOrigin.Headers.Add("Origin", "http://example.test");
        using var originResponse = await host.Client.SendAsync(foreignOrigin);
        await SimulationApiTests.AssertErrorAsync(originResponse, HttpStatusCode.BadRequest, "INVALID_REQUEST");
        Assert.False(originResponse.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task NonLoopbackConnectionIsRejectedEvenWithLocalHostAndForwardedHeaders()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.10");
        context.Request.Host = new HostString("localhost");
        context.Request.Headers["X-Forwarded-For"] = "127.0.0.1";
        using var body = new MemoryStream();
        context.Response.Body = body;
        var middleware = new LocalAccessMiddleware(_ => throw new InvalidOperationException("Reached protected pipeline."));

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
    }

    [Fact]
    public async Task StaticFilesAndSameOriginApiRequestsShareTheLoopbackHost()
    {
        DirectoryInfo webRoot = Directory.CreateTempSubdirectory("ramify-api-");
        string index = Path.Combine(webRoot.FullName, "index.html");
        try
        {
            await File.WriteAllTextAsync(index, "<!doctype html><title>Test fixture</title>");
            await using var host = await SimulationApiHost.StartAsync(webRoot: webRoot.FullName, environment: "Production");
            Assert.Contains("Test fixture", await host.Client.GetStringAsync("/"));

            using var request = new HttpRequestMessage(HttpMethod.Post, Route);
            request.Headers.Add("Origin", host.Client.BaseAddress!.GetLeftPart(UriPartial.Authority));
            using var response = await host.Client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        }
        finally
        {
            File.Delete(index);
            webRoot.Delete();
        }
    }

    private sealed class FaultingSessionManager : ISimulationSessionManager
    {
        public const string InternalDetail = "Private test failure detail.";

        public Guid? Create() => throw new InvalidOperationException(InternalDetail);
        public IMemorySimulationService? Get(Guid simulationId) => throw new InvalidOperationException(InternalDetail);
        public bool Delete(Guid simulationId) => throw new InvalidOperationException(InternalDetail);
    }

    private sealed class ExceptionLog : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<Exception> Errors { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel) && exception is not null)
            {
                Errors.Enqueue(exception);
            }
        }

        public void Dispose()
        {
        }
    }
}
