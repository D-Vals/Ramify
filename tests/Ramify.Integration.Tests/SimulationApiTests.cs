#nullable enable

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Ramify.Application.Interfaces;
using Ramify.Application.Models.Simulation;
using Ramify.Application.Services;
using Ramify.Domain.Allocation;
using Ramify.UI.Models.Responses;

namespace Ramify.Integration.Tests;

public class SimulationApiTests
{
    private const string Route = "/api/simulations";

    [Fact]
    public async Task CreateReturnsAServerGeneratedIdLocationAndBase64Snapshot()
    {
        await using var host = await SimulationApiHost.StartAsync();
        using var response = await host.Client.PostAsJsonAsync(Route, new { simulationId = Guid.Empty });
        AssertStatus(HttpStatusCode.Created, response);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Guid id = body.GetProperty("simulationId").GetGuid();
        Assert.NotEqual(Guid.Empty, id);
        Assert.Equal(Route + "/" + id, response.Headers.Location?.AbsolutePath);

        JsonElement snapshot = body.GetProperty("snapshot");
        JsonElement bytes = snapshot.GetProperty("bytes");
        Assert.Equal(JsonValueKind.String, bytes.ValueKind);
        Assert.Equal(new byte[4096], bytes.GetBytesFromBase64());
        Assert.Equal(4096, snapshot.GetProperty("capacity").GetInt32());
        Assert.Equal(0, snapshot.GetProperty("strategy").GetInt32());
        Assert.Equal(4, snapshot.GetProperty("regions").GetArrayLength());
        Assert.Equal(2048, snapshot.GetProperty("statistics").GetProperty("freeBytes").GetInt32());

        using var retrieved = await host.Client.GetAsync(response.Headers.Location);
        AssertStatus(HttpStatusCode.OK, retrieved);
    }

    [Fact]
    public async Task MutationsPersistAndRemainIsolatedFromOtherSessions()
    {
        await using var host = await SimulationApiHost.StartAsync();
        HttpClient client = host.Client;
        string first = await CreateAsync(client);
        string second = await CreateAsync(client);
        Assert.NotEqual(first, second);
        using var allocation = await client.PostAsJsonAsync(first + "/allocate", new { requestedSize = 100 });
        var allocated = await ReadOperationAsync(HttpStatusCode.OK, allocation);
        Assert.True(allocated.Success);
        Assert.Equal(new AllocationSnapshot("1", 1024, 100, 100), Assert.Single(allocated.Snapshot.Allocations));
        Assert.Equal(100, (await RetrieveAsync(client, first)).Statistics.AllocatedBytes);
        Assert.Empty((await RetrieveAsync(client, second)).Allocations);

        using var changed = await client.PutAsJsonAsync(first + "/strategy", new { strategy = 1 });
        var bestFit = await ReadSnapshotAsync(changed);
        Assert.Equal(AllocationStrategyType.BestFit, bestFit.Strategy);
        Assert.Equal(allocated.Snapshot.Allocations, bestFit.Allocations);
        Assert.Equal(AllocationStrategyType.FirstFit, (await RetrieveAsync(client, second)).Strategy);

        using var freed = await client.PostAsJsonAsync(first + "/free", new { allocationId = "1" });
        var released = await ReadOperationAsync(HttpStatusCode.OK, freed);
        Assert.True(released.Success);
        Assert.Empty(released.Snapshot.Allocations);
        await AssertResetAsync(client, first);
    }

    [Fact]
    public async Task StrategySwitchChangesTheHoleSelectedBySubsequentAllocations()
    {
        await using var host = await SimulationApiHost.StartAsync();
        HttpClient client = host.Client;
        string session = await CreateAsync(client);
        foreach (int size in new[] { 300, 100, 150, 100 })
        {
            using var response = await client.PostAsJsonAsync(session + "/allocate", new { requestedSize = size });
            Assert.True((await ReadOperationAsync(HttpStatusCode.OK, response)).Success);
        }
        foreach (string id in new[] { "1", "3" })
        {
            using var response = await client.PostAsJsonAsync(session + "/free", new { allocationId = id });
            Assert.True((await ReadOperationAsync(HttpStatusCode.OK, response)).Success);
        }

        using var selected = await client.PutAsJsonAsync(session + "/strategy", new { strategy = 1 });
        Assert.Equal(AllocationStrategyType.BestFit, (await ReadSnapshotAsync(selected)).Strategy);
        using var allocation = await client.PostAsJsonAsync(session + "/allocate", new { requestedSize = 120 });
        var updated = await ReadOperationAsync(HttpStatusCode.OK, allocation);
        Assert.Contains(new AllocationSnapshot("5", 1424, 120, 120), updated.Snapshot.Allocations);
    }

    [Fact]
    public async Task ExpectedFailuresReturnStableCodesAndUnchangedSnapshots()
    {
        await using var host = await SimulationApiHost.StartAsync();
        HttpClient client = host.Client;
        string session = await CreateAsync(client);
        using var success = await client.PostAsJsonAsync(session + "/allocate", new { requestedSize = 2048 });
        var before = (await ReadOperationAsync(HttpStatusCode.OK, success)).Snapshot;

        using var exhausted = await client.PostAsJsonAsync(session + "/allocate", new { requestedSize = 1 });
        var allocation = await ReadOperationAsync(HttpStatusCode.Conflict, exhausted);
        Assert.False(allocation.Success);
        Assert.Equal("INSUFFICIENT_MEMORY", allocation.ErrorCode);
        Assert.Equal(before.Statistics, allocation.Snapshot.Statistics);
        Assert.Equal(before.Blocks, allocation.Snapshot.Blocks);
        Assert.Equal(before.Allocations, allocation.Snapshot.Allocations);

        using var unknown = await client.PostAsJsonAsync(session + "/free", new { allocationId = "0" });
        var release = await ReadOperationAsync(HttpStatusCode.NotFound, unknown);
        Assert.False(release.Success);
        Assert.Equal("ALLOCATION_NOT_FOUND", release.ErrorCode);
        Assert.Equal(before.Allocations, release.Snapshot.Allocations);
        Assert.Equal(before.Blocks, release.Snapshot.Blocks);
        Assert.Equal(before.Statistics, (await RetrieveAsync(client, session)).Statistics);
    }

    [Fact]
    public async Task DeleteRemovesTheSessionAndAllOperationsRejectUnknownSessions()
    {
        await using var host = await SimulationApiHost.StartAsync();
        HttpClient client = host.Client;
        string session = await CreateAsync(client);
        using var deleted = await client.DeleteAsync(session);
        AssertStatus(HttpStatusCode.NoContent, deleted);
        Assert.Empty(await deleted.Content.ReadAsByteArrayAsync());

        using var get = await client.GetAsync(session);
        using var allocate = await client.PostAsJsonAsync(session + "/allocate", new { requestedSize = 1 });
        using var free = await client.PostAsJsonAsync(session + "/free", new { allocationId = "1" });
        using var reset = await client.PostAsync(session + "/reset", null);
        using var strategy = await client.PutAsJsonAsync(session + "/strategy", new { strategy = 0 });
        using var delete = await client.DeleteAsync(session);
        foreach (HttpResponseMessage response in new[] { get, allocate, free, reset, strategy, delete })
        {
            await AssertErrorAsync(response, HttpStatusCode.NotFound, "SIMULATION_NOT_FOUND");
        }
    }

    [Theory]
    [InlineData("allocate", null)]
    [InlineData("allocate", "{")]
    [InlineData("allocate", "{}")]
    [InlineData("allocate", "null")]
    [InlineData("allocate", "{\"requestedSize\":0}")]
    [InlineData("allocate", "{\"requestedSize\":-1}")]
    [InlineData("allocate", "{\"requestedSize\":\"1\"}")]
    [InlineData("allocate", "{\"requestedSize\":2147483648}")]
    [InlineData("strategy", "{}")]
    [InlineData("strategy", "{\"strategy\":null}")]
    [InlineData("strategy", "{\"strategy\":2}")]
    [InlineData("strategy", "{\"strategy\":\"0\"}")]
    [InlineData("free", "{}")]
    [InlineData("free", "{\"allocationId\":null}")]
    [InlineData("free", "{\"allocationId\":1}")]
    [InlineData("free", "{\"allocationId\":\"\"}")]
    [InlineData("free", "{\"allocationId\":\"+1\"}")]
    [InlineData("free", "{\"allocationId\":\"-1\"}")]
    [InlineData("free", "{\"allocationId\":\" 1\"}")]
    [InlineData("free", "{\"allocationId\":\"1\\u0000\"}")]
    [InlineData("free", "{\"allocationId\":\"1.0\"}")]
    [InlineData("free", "{\"allocationId\":\"18446744073709551616\"}")]
    public async Task InvalidBodiesAreRejectedWithoutMutatingTheSession(string action, string? body)
    {
        await using var host = await SimulationApiHost.StartAsync();
        HttpClient client = host.Client;
        string session = await CreateAsync(client);
        using var request = new HttpRequestMessage(action == "strategy" ? HttpMethod.Put : HttpMethod.Post, session + "/" + action)
        {
            Content = body is null ? null : new StringContent(body, Encoding.UTF8, "application/json")
        };
        using var response = await client.SendAsync(request);

        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "INVALID_REQUEST");
        var snapshot = await RetrieveAsync(client, session);
        Assert.Empty(snapshot.Allocations);
        Assert.Equal(AllocationStrategyType.FirstFit, snapshot.Strategy);
    }

    [Fact]
    public async Task MalformedSessionIdAndUnsupportedBodyTypeReturnBadRequest()
    {
        await using var host = await SimulationApiHost.StartAsync();
        using var invalidId = await host.Client.GetAsync(Route + "/not-a-guid");
        await AssertErrorAsync(invalidId, HttpStatusCode.BadRequest, "INVALID_REQUEST");

        string session = await CreateAsync(host.Client);
        using var content = new StringContent("requestedSize=1");
        using var response = await host.Client.PostAsync(session + "/allocate", content);
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "INVALID_REQUEST");
    }

    [Fact]
    public async Task ConcurrentCreationIsCappedAndDeletionReopensCapacity()
    {
        await using var host = await SimulationApiHost.StartAsync();
        var responses = await Task.WhenAll(Enumerable.Range(0, 48).Select(_ => host.Client.PostAsync(Route, null)));
        try
        {
            var created = responses.Where(response => response.StatusCode == HttpStatusCode.Created).ToArray();
            Assert.Equal(16, created.Length);
            Assert.Equal(16, created.Select(response => response.Headers.Location).Distinct().Count());
            var rejected = responses.Except(created).ToArray();
            Assert.Equal(32, rejected.Length);
            foreach (var response in rejected)
            {
                await AssertErrorAsync(response, HttpStatusCode.Conflict, "SIMULATION_LIMIT_REACHED");
            }

            using var invalid = await host.Client.PostAsJsonAsync(Route, new { capacity = 128 });
            await AssertErrorAsync(invalid, HttpStatusCode.BadRequest, "INVALID_REQUEST");
            using var deleted = await host.Client.DeleteAsync(created[0].Headers.Location);
            AssertStatus(HttpStatusCode.NoContent, deleted);
            using var replacement = await host.Client.PostAsync(Route, null);
            AssertStatus(HttpStatusCode.Created, replacement);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Theory]
    [InlineData("{}", 4096)]
    [InlineData("null", 4096)]
    [InlineData("{\"capacity\":null}", 4096)]
    [InlineData("{\"capacity\":64}", 64)]
    [InlineData("{\"capacity\":256}", 256)]
    [InlineData("{\"capacity\":1024}", 1024)]
    [InlineData("{\"capacity\":4096}", 4096)]
    public async Task CreationAcceptsOptionalCapacityAndKeepsSessionsIndependent(string json, int capacity)
    {
        await using var host = await SimulationApiHost.StartAsync();
        string other = await CreateAsync(host.Client);
        using var response = await host.Client.PostAsync(Route, new StringContent(json, Encoding.UTF8, "application/json"));
        AssertStatus(HttpStatusCode.Created, response);
        var current = Assert.IsType<CreateSimulationResponse>(await response.Content.ReadFromJsonAsync<CreateSimulationResponse>());
        Assert.Equal(capacity, current.Snapshot.Capacity);
        Assert.Equal(new byte[capacity], current.Snapshot.Bytes);
        Assert.Equal(capacity / 2, current.Snapshot.Statistics.FreeBytes);
        Assert.Equal(capacity, (await RetrieveAsync(host.Client, response.Headers.Location!.AbsolutePath)).Capacity);
        using var allocated = await host.Client.PostAsJsonAsync(response.Headers.Location.AbsolutePath + "/allocate", new { requestedSize = 1 });
        Assert.True((await ReadOperationAsync(HttpStatusCode.OK, allocated)).Success);
        Assert.Empty((await RetrieveAsync(host.Client, other)).Allocations);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("64")]
    [InlineData("{")]
    [InlineData("{\"capacity\":128}")]
    [InlineData("{\"capacity\":64.5}")]
    [InlineData("{\"capacity\":\"64\"}")]
    public async Task CreationRejectsMalformedAndUnsupportedCapacity(string json)
    {
        await using var host = await SimulationApiHost.StartAsync();
        using var response = await host.Client.PostAsync(Route, new StringContent(json, Encoding.UTF8, "application/json"));
        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "INVALID_REQUEST");
    }

    [Fact]
    public async Task ReplayedMutationIsRejectedAndGetShowsOneAllocation()
    {
        await using var host = await SimulationApiHost.StartAsync();
        string session = await CreateAsync(host.Client);
        Guid requestId = Guid.NewGuid();

        var responses = await Task.WhenAll(
            SendTaggedPostAsync(host.Client, session + "/allocate", requestId, new { requestedSize = 5 }),
            SendTaggedPostAsync(host.Client, session + "/allocate", requestId, new { requestedSize = 5 }));
        using var first = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        using var replay = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.True((await ReadOperationAsync(HttpStatusCode.OK, first)).Success);
        await AssertErrorAsync(replay, HttpStatusCode.Conflict, "MUTATION_OUTCOME_UNKNOWN");
        var reconciled = await RetrieveAsync(host.Client, session);
        Assert.Equal(5, reconciled.Statistics.AllocatedBytes);
        Assert.Equal("1", Assert.Single(reconciled.Allocations).Id);
    }

    [Fact]
    public async Task ReplayedCreationDoesNotConsumeAnotherSlot()
    {
        await using var host = await SimulationApiHost.StartAsync();
        Guid requestId = Guid.NewGuid();
        using var created = await SendTaggedPostAsync(host.Client, Route, requestId, new { capacity = 64 });
        AssertStatus(HttpStatusCode.Created, created);
        using var replay = await SendTaggedPostAsync(host.Client, Route, requestId, new { capacity = 64 });
        await AssertErrorAsync(replay, HttpStatusCode.Conflict, "MUTATION_OUTCOME_UNKNOWN");

        for (int index = 0; index < 15; index++) await CreateAsync(host.Client);
        using var full = await host.Client.PostAsync(Route, null);
        await AssertErrorAsync(full, HttpStatusCode.Conflict, "SIMULATION_LIMIT_REACHED");
    }

    private static async Task<HttpResponseMessage> SendTaggedPostAsync(HttpClient client, string path, Guid requestId, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("X-Ramify-Request-Id", requestId.ToString("D"));
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task LargestAllocationIdentityRoundTripsAsAJsonString()
    {
        await using var host = await SimulationApiHost.StartAsync();
        string session = await CreateAsync(host.Client);
        Guid sessionId = Guid.Parse(session[(Route.Length + 1)..]);
        var manager = host.App.Services.GetRequiredService<ISimulationSessionManager>();
        SeedLastAllocationId(Assert.IsType<MemorySimulationService>(manager.Get(sessionId)));

        using var allocated = await host.Client.PostAsJsonAsync(session + "/allocate", new { requestedSize = 1 });
        AssertStatus(HttpStatusCode.OK, allocated);
        JsonElement body = await allocated.Content.ReadFromJsonAsync<JsonElement>();
        string id = ulong.MaxValue.ToString(CultureInfo.InvariantCulture);
        Assert.Equal(id, body.GetProperty("snapshot").GetProperty("allocations")[0].GetProperty("id").GetString());
        Assert.Equal(id, body.GetProperty("snapshot").GetProperty("blocks")[0].GetProperty("allocationId").GetString());

        using var freed = await host.Client.PostAsJsonAsync(session + "/free", new { allocationId = id });
        var release = await ReadOperationAsync(HttpStatusCode.OK, freed);
        Assert.True(release.Success);
        Assert.Empty(release.Snapshot.Allocations);
    }

    private static async Task AssertResetAsync(HttpClient client, string session)
    {
        using var allocated = await client.PostAsJsonAsync(session + "/allocate", new { requestedSize = 16 });
        Assert.True((await ReadOperationAsync(HttpStatusCode.OK, allocated)).Success);
        using var response = await client.PostAsync(session + "/reset", null);
        var reset = await ReadSnapshotAsync(response);
        Assert.Empty(reset.Allocations);
        Assert.Equal(new byte[4096], reset.Bytes);
        Assert.Equal(AllocationStrategyType.BestFit, reset.Strategy);
        using var next = await client.PostAsJsonAsync(session + "/allocate", new { requestedSize = 8 });
        Assert.Equal("3", Assert.Single((await ReadOperationAsync(HttpStatusCode.OK, next)).Snapshot.Allocations).Id);
    }

    private static void SeedLastAllocationId(MemorySimulationService simulation)
    {
        // Reach the serialization boundary through the real service without a production test hook.
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        FieldInfo? heapField = typeof(MemorySimulationService).GetField("_heap", fields);
        Assert.NotNull(heapField);
        FieldInfo? counter = typeof(HeapAllocator).GetField("_lastAllocationId", fields);
        Assert.NotNull(counter);
        counter.SetValue(heapField.GetValue(simulation), ulong.MaxValue - 1);
    }

    private static async Task<string> CreateAsync(HttpClient client)
    {
        using var response = await client.PostAsync(Route, null);
        AssertStatus(HttpStatusCode.Created, response);
        var created = Assert.IsType<CreateSimulationResponse>(await response.Content.ReadFromJsonAsync<CreateSimulationResponse>());
        return Route + "/" + created.SimulationId;
    }

    private static async Task<SimulationSnapshot> RetrieveAsync(HttpClient client, string session)
    {
        using var response = await client.GetAsync(session);
        return await ReadSnapshotAsync(response);
    }

    private static async Task<SimulationSnapshot> ReadSnapshotAsync(HttpResponseMessage response)
    {
        AssertStatus(HttpStatusCode.OK, response);
        return Assert.IsType<SimulationSnapshot>(await response.Content.ReadFromJsonAsync<SimulationSnapshot>());
    }

    private static async Task<SimulationOperationResult> ReadOperationAsync(HttpStatusCode status, HttpResponseMessage response)
    {
        AssertStatus(status, response);
        return Assert.IsType<SimulationOperationResult>(await response.Content.ReadFromJsonAsync<SimulationOperationResult>());
    }

    internal static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        AssertStatus(status, response);
        JsonElement body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(code, Assert.Single(body.EnumerateObject()).Value.GetString());
        Assert.Equal(code, body.GetProperty("errorCode").GetString());
    }

    private static void AssertStatus(HttpStatusCode status, HttpResponseMessage response)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }
}
