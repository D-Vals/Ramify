#nullable enable

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Ramify.UI.Models.Responses;

namespace Ramify.Integration.Tests;

public sealed class ExecutionApiTests
{
    [Fact]
    public async Task ExecutionRoutesKeepSnapshotsAtomicAndRejectStaleIds()
    {
        await using var host = await SimulationApiHost.StartAsync();
        string path = await CreateAsync(host.Client);
        using var load = await host.Client.PostAsJsonAsync(path + "/execution/load", new { source = "int a = 6; print(a);" });
        var initial = (await load.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("snapshot");
        Assert.Equal("Ready", initial.GetProperty("status").GetString());
        string execution = path + "/execution/" + initial.GetProperty("executionId").GetGuid();
        using var manual = await host.Client.PostAsJsonAsync(path + "/free", new { allocationId = "1" });
        Assert.Equal(HttpStatusCode.Conflict, manual.StatusCode);
        using var step = await host.Client.PostAsync(execution + "/step", null);
        var stepped = await step.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Paused", stepped.GetProperty("status").GetString());
        Assert.Equal(1, stepped.GetProperty("statementsExecuted").GetInt32());
        using var run = await host.Client.PostAsync(execution + "/run", null);
        var done = await run.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Completed", done.GetProperty("status").GetString());
        Assert.Equal("6", done.GetProperty("output")[0].GetString());
        Assert.True(run.Headers.CacheControl?.NoStore);
        using var reset = await host.Client.PostAsync(path + "/reset", null);
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        using var stale = await host.Client.PostAsync(execution + "/stop", null);
        await SimulationApiTests.AssertErrorAsync(stale, HttpStatusCode.Conflict, "EXECUTION_NOT_CURRENT");
        var idle = await host.Client.GetFromJsonAsync<JsonElement>(path + "/execution");
        Assert.Equal("Idle", idle.GetProperty("status").GetString());
    }

    [Fact]
    public async Task TaggedReplayRejectsDuplicateAndDifferentCommandWithoutReexecuting()
    {
        await using var host = await SimulationApiHost.StartAsync();
        string path = await CreateAsync(host.Client);
        string tag = Guid.NewGuid().ToString("D");
        using var first = await LoadAsync(host.Client, path, tag, "print(1);");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using var duplicate = await LoadAsync(host.Client, path, tag, "print(1);");
        await SimulationApiTests.AssertErrorAsync(duplicate, HttpStatusCode.Conflict, "MUTATION_OUTCOME_UNKNOWN");
        using var conflict = await LoadAsync(host.Client, path, tag, "print(2);");
        await SimulationApiTests.AssertErrorAsync(conflict, HttpStatusCode.Conflict, "REQUEST_TAG_CONFLICT");
        string other = await CreateAsync(host.Client);
        using var crossSession = await LoadAsync(host.Client, other, tag, "print(1);");
        await SimulationApiTests.AssertErrorAsync(crossSession, HttpStatusCode.Conflict, "REQUEST_TAG_CONFLICT");
        var idle = await host.Client.GetFromJsonAsync<JsonElement>(other + "/execution");
        Assert.Equal("Idle", idle.GetProperty("status").GetString());
    }

    [Fact]
    public async Task SourceAndTransportLimitsHaveDistinctResponses()
    {
        await using var host = await SimulationApiHost.StartAsync();
        string path = await CreateAsync(host.Client) + "/execution/load";
        using var malformed = await host.Client.PostAsJsonAsync(path, new { });
        await SimulationApiTests.AssertErrorAsync(malformed, HttpStatusCode.BadRequest, "INVALID_REQUEST");
        using var source = await host.Client.PostAsJsonAsync(path, new { source = new string('x', 8193) });
        Assert.Equal(HttpStatusCode.OK, source.StatusCode);
        var rejected = await source.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("SOURCE_LIMIT", rejected.GetProperty("diagnostics")[0].GetProperty("code").GetString());
        using var transport = await host.Client.PostAsJsonAsync(path, new { source = new string('x', 65536) });
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, transport.StatusCode);
    }

    [Fact]
    public async Task EmptyProgramCompletesWithoutExecutingAndIdleStatusIsIsolated()
    {
        await using var host = await SimulationApiHost.StartAsync();
        string session = await CreateAsync(host.Client);
        string other = await CreateAsync(host.Client);
        using var load = await host.Client.PostAsJsonAsync(session + "/execution/load", new { source = "" });
        Assert.Equal(HttpStatusCode.OK, load.StatusCode);
        var loaded = (await load.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("snapshot");
        using var step = await host.Client.PostAsync(session + "/execution/" + loaded.GetProperty("executionId").GetGuid() + "/step", null);
        var completed = await step.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Completed", completed.GetProperty("status").GetString());
        Assert.Equal(0, completed.GetProperty("statementsExecuted").GetInt32());
        var idle = await host.Client.GetFromJsonAsync<JsonElement>(other + "/execution");
        Assert.Equal("Idle", idle.GetProperty("status").GetString());
    }

    [Fact]
    public async Task CharacterArraysKeepSnapshotShapeAndFaultsDoNotCrossObjectsOrSessions()
    {
        await using var host = await SimulationApiHost.StartAsync();
        string path = await CreateAsync(host.Client);
        string other = await CreateAsync(host.Client);
        const string source = """
            char neighbor[] = "";
            char s[3] = "<b>"; print(s[0]); print(s);
            """;
        using var load = await host.Client.PostAsJsonAsync(path + "/execution/load", new { source });
        var loaded = await load.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(loaded.GetProperty("accepted").GetBoolean());
        string execution = path + "/execution/" + loaded.GetProperty("snapshot").GetProperty("executionId").GetGuid();
        using var run = await host.Client.PostAsync(execution + "/run", null);
        var result = await run.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Faulted", result.GetProperty("status").GetString());
        Assert.Equal("<", Assert.Single(result.GetProperty("output").EnumerateArray()).GetString());
        var array = result.GetProperty("variables")[1];
        Assert.Equal("char[3]", array.GetProperty("type").GetString());
        Assert.Equal("60", array.GetProperty("address").GetString());
        Assert.True(array.GetProperty("isInitialized").GetBoolean());
        Assert.Equal(new byte[] { 60, 98, 62, 0 }, result.GetProperty("memory").GetProperty("bytes").GetBytesFromBase64()[60..]);
        var fault = Assert.Single(result.GetProperty("diagnostics").EnumerateArray());
        Assert.Equal("UNTERMINATED_STRING", fault.GetProperty("code").GetString());
        Assert.Equal(2, fault.GetProperty("span").GetProperty("line").GetInt32());
        var idle = await host.Client.GetFromJsonAsync<JsonElement>(other + "/execution");
        Assert.Equal(new byte[64], idle.GetProperty("memory").GetProperty("bytes").GetBytesFromBase64());
    }

    [Fact]
    public async Task ReplayHistoryEvictsOldestCompletedTagAtItsBound()
    {
        await using var host = await SimulationApiHost.StartAsync();
        string path = await CreateAsync(host.Client);
        Guid oldest = Guid.NewGuid();
        using var initial = await TaggedReset(host.Client, path, oldest);
        Assert.Equal(HttpStatusCode.OK, initial.StatusCode);
        for (int index = 0; index < 1024; index++)
        {
            using var reset = await TaggedReset(host.Client, path, Guid.NewGuid());
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        }
        using var reused = await TaggedReset(host.Client, path, oldest);
        Assert.Equal(HttpStatusCode.OK, reused.StatusCode);
    }

    private static async Task<HttpResponseMessage> TaggedReset(HttpClient client, string path, Guid tag)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path + "/reset");
        request.Headers.Add("X-Ramify-Request-Id", tag.ToString("D"));
        return await client.SendAsync(request);
    }

    private static async Task<string> CreateAsync(HttpClient client)
    {
        using var response = await client.PostAsJsonAsync("/api/simulations", new { capacity = 64 });
        var created = Assert.IsType<CreateSimulationResponse>(await response.Content.ReadFromJsonAsync<CreateSimulationResponse>());
        return "/api/simulations/" + created.SimulationId;
    }

    private static async Task<HttpResponseMessage> LoadAsync(HttpClient client, string route, string tag, string source)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, route + "/execution/load") { Content = JsonContent.Create(new { source }) };
        request.Headers.Add("X-Ramify-Request-Id", tag);
        return await client.SendAsync(request);
    }
}
