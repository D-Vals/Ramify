#nullable enable

using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Ramify.Application.Models.Programs;

namespace Ramify.Integration.Tests;

public sealed class SavedProgramApiTests
{
    private const string Route = "/api/saved-programs";

    [Fact]
    public async Task CrudAndMigrationSurviveRestartWithoutPersistingSimulation()
    {
        using var database = new TestDatabase();
        string location;
        Guid simulation;
        const string source = "char s[] = \"<b>\";\r\nprint(s);";
        await using (var host = await SimulationApiHost.StartAsync(databasePath: database.Path))
        {
            using var created = await host.Client.PostAsJsonAsync(Route, Input("  O'Brien <b>  ", source));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            Assert.True(created.Headers.CacheControl?.NoStore);
            location = created.Headers.Location!.PathAndQuery;
            var program = (await created.Content.ReadFromJsonAsync<SavedProgram>())!;
            Assert.Equal("O'Brien <b>", program.Name);
            Assert.Equal(source, program.Source);
            using var live = await host.Client.PostAsJsonAsync("/api/simulations", new { capacity = 64 });
            simulation = (await live.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("simulationId").GetGuid();
            using var reopened = await host.Client.GetAsync(location);
            Assert.Equal(program, await reopened.Content.ReadFromJsonAsync<SavedProgram>());
        }
        await using var restarted = await SimulationApiHost.StartAsync(databasePath: database.Path);
        Assert.Equal(source, (await restarted.Client.GetFromJsonAsync<SavedProgram>(location))!.Source);
        using var missingSession = await restarted.Client.GetAsync($"/api/simulations/{simulation}");
        Assert.Equal(HttpStatusCode.NotFound, missingSession.StatusCode);
        using var removed = await restarted.Client.DeleteAsync(location);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        using var gone = await restarted.Client.GetAsync(location);
        await SimulationApiTests.AssertErrorAsync(gone, HttpStatusCode.NotFound, "SAVED_PROGRAM_NOT_FOUND");
    }

    [Fact]
    public async Task SortsInSqliteAndNeverMovesModificationTimeBackwards()
    {
        using var database = new TestDatabase();
        var clock = new TestClock { Now = DateTimeOffset.Parse("2026-11-30T10:00:00Z") };
        await using var host = await SimulationApiHost.StartAsync(
            builder => builder.Services.AddSingleton<TimeProvider>(clock), databasePath: database.Path);
        var first = await Create(host.Client, "first");
        clock.Now = clock.Now.AddDays(2);
        var second = await Create(host.Client, "second");
        var third = await Create(host.Client, "third");
        clock.Now = clock.Now.AddDays(-1);
        using var updated = await host.Client.PutAsJsonAsync($"{Route}/{second.Id}", Input("updated"));
        var result = (await updated.Content.ReadFromJsonAsync<SavedProgram>())!;
        Assert.Equal("updated", result.Name);
        Assert.Equal(second.ModifiedAt, result.ModifiedAt);
        Assert.Equal(second.CreatedAt, result.CreatedAt);
        var list = await host.Client.GetFromJsonAsync<JsonElement>(Route);
        Assert.All(list.EnumerateArray(), item => Assert.False(item.TryGetProperty("source", out _)));
        Assert.Equal(new[] { second.Id, third.Id }.OrderBy(id => id.ToString("D"), StringComparer.Ordinal).Append(first.Id),
            list.EnumerateArray().Select(item => item.GetProperty("id").GetGuid()));
        clock.Now = clock.Now.AddDays(3);
        using var newest = await host.Client.PutAsJsonAsync($"{Route}/{first.Id}", Input("newest"));
        var ordered = (await host.Client.GetFromJsonAsync<SavedProgramSummary[]>(Route))!;
        Assert.Equal(first.Id, ordered[0].Id);
        Assert.Equal(clock.Now, ordered[0].ModifiedAt);
    }

    [Fact]
    public async Task SeparateHostsCannotOversubscribeTheLastSlot()
    {
        using var database = new TestDatabase();
        await using var first = await SimulationApiHost.StartAsync(databasePath: database.Path);
        await using var second = await SimulationApiHost.StartAsync(databasePath: database.Path);
        for (int index = 0; index < 127; index++) await Create(first.Client, $"Item {index}");
        Task<HttpStatusCode>[] attempts = Enumerable.Range(0, 8)
            .Select(index => TryCreate(index % 2 == 0 ? first.Client : second.Client)).ToArray();
        var results = await Task.WhenAll(attempts);
        Assert.Equal(1, results.Count(status => status == HttpStatusCode.Created));
        Assert.Equal(7, results.Count(status => status == HttpStatusCode.Conflict));
        Assert.Equal(128, (await first.Client.GetFromJsonAsync<SavedProgramSummary[]>(Route))!.Length);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"name":" ","source":"","capacity":64,"strategy":0}""")]
    [InlineData("""{"name":"x","source":null,"capacity":64,"strategy":0}""")]
    [InlineData("""{"name":"x","source":"","capacity":"64","strategy":0}""")]
    [InlineData("""{"name":"x","source":"","capacity":64,"strategy":3}""")]
    [InlineData("""{"name":"x","source":"","capacity":64}""")]
    public async Task RejectsInvalidRequests(string json)
    {
        using var database = new TestDatabase();
        await using var host = await SimulationApiHost.StartAsync(databasePath: database.Path);
        using var body = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await host.Client.PostAsync(Route, body);
        await SimulationApiTests.AssertErrorAsync(response, HttpStatusCode.BadRequest, "INVALID_REQUEST");
    }

    [Fact]
    public async Task EnforcesReplayOriginRequestSizeAndCsp()
    {
        using var database = new TestDatabase();
        await using var host = await SimulationApiHost.StartAsync(databasePath: database.Path);
        string tag = Guid.NewGuid().ToString("D");
        using var first = await TaggedCreate(host.Client, tag, "name");
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Contains("script-src 'self'", Assert.Single(first.Headers.GetValues("Content-Security-Policy")));
        using var duplicate = await TaggedCreate(host.Client, tag, " name ");
        await SimulationApiTests.AssertErrorAsync(duplicate, HttpStatusCode.Conflict, "MUTATION_OUTCOME_UNKNOWN");
        using var conflict = await TaggedCreate(host.Client, tag, "other");
        await SimulationApiTests.AssertErrorAsync(conflict, HttpStatusCode.Conflict, "REQUEST_TAG_CONFLICT");
        using var foreign = new HttpRequestMessage(HttpMethod.Get, Route);
        foreign.Headers.Add("Origin", "https://example.test");
        using var forbidden = await host.Client.SendAsync(foreign);
        Assert.Equal(HttpStatusCode.BadRequest, forbidden.StatusCode);
        using var length = await host.Client.PostAsJsonAsync(Route, Input("long", new string('x', 8193)));
        Assert.Equal(HttpStatusCode.BadRequest, length.StatusCode);
        using var transport = await host.Client.PostAsJsonAsync(Route, Input("long", new string('x', 65536)));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, transport.StatusCode);
        Assert.Single((await host.Client.GetFromJsonAsync<SavedProgramSummary[]>(Route))!);
    }

    private static object Input(string name, string source = "") => new { name, source, capacity = 64, strategy = 1 };

    private static async Task<SavedProgram> Create(HttpClient client, string name)
    {
        using var response = await client.PostAsJsonAsync(Route, Input(name));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<SavedProgram>())!;
    }

    private static async Task<HttpStatusCode> TryCreate(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync(Route, Input("last slot"));
        return response.StatusCode;
    }

    private static async Task<HttpResponseMessage> TaggedCreate(HttpClient client, string tag, string name)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Route) { Content = JsonContent.Create(Input(name)) };
        request.Headers.Add("X-Ramify-Request-Id", tag);
        return await client.SendAsync(request);
    }

    private sealed class TestDatabase : IDisposable
    {
        internal string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"ramify-{Guid.NewGuid():N}.db");
        public void Dispose() => File.Delete(Path);
    }

    private sealed class TestClock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
