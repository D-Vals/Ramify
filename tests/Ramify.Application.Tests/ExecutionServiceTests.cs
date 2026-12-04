#nullable enable

using Ramify.Application.Models.Execution;
using Ramify.Application.Models.Simulation;
using Ramify.Application.Services;

namespace Ramify.Application.Tests;

public sealed class ExecutionServiceTests
{
    [Fact]
    public void LoadValidatesEntireProgramBeforeResetAndKeepsIdentityProgression()
    {
        var service = new MemorySimulationService(64);
        Assert.True(service.Allocate(4).Success);
        var rejected = service.Load("int *p = malloc(4); p[0] = 9; print(missing);");
        Assert.False(rejected.Accepted);
        Assert.Equal("UNKNOWN_SYMBOL", Assert.Single(rejected.Diagnostics).Code);
        Assert.Equal("1", Assert.Single(rejected.Snapshot.Memory.Allocations).Id);

        var loaded = service.Load("int *p = malloc(4); p[0] = 9; print(*p);").Snapshot;
        Guid id = Assert.IsType<Guid>(loaded.ExecutionId);
        Assert.Empty(loaded.Memory.Allocations);
        Assert.Equal("2", Assert.Single(service.Step(id).Memory.Allocations).Id);
        var done = service.RunBatch(id);
        Assert.Equal(ExecutionStatus.Completed, done.Status);
        Assert.Equal("9", Assert.Single(done.Output));
    }

    [Fact]
    public void ManualReleaseMarksRetainedVariablesStaleAndResetClearsMemory()
    {
        var service = new MemorySimulationService(64);
        service.SetStrategy(AllocationStrategyType.BestFit);
        Guid id = Assert.IsType<Guid>(service.Load("int *p = malloc(4); *p = 42;").Snapshot.ExecutionId);
        var done = service.RunBatch(id);
        ulong allocation = ulong.Parse(Assert.Single(done.Memory.Allocations).Id);
        Assert.True(service.Free(allocation).Success);
        Assert.True(service.Allocate(4).Success);
        var retained = service.GetExecution();
        Assert.Equal("STALE", Assert.Single(retained.Variables).PointerState);
        Assert.Equal(42, retained.Memory.Bytes[16]);
        Assert.Equal(new byte[64], service.Reset().Bytes);
        Assert.Equal(ExecutionStatus.Idle, service.GetExecution().Status);
        Assert.Equal(AllocationStrategyType.BestFit, service.GetSnapshot().Strategy);
        Assert.Throws<SimulationExecutionConflictException>(() => service.Step(id));
    }

    [Fact]
    public void RunningAndSteppingAgreeAndStopKeepsTheLastCommittedBytes()
    {
        const string source = "int a = 2; int *p = &a; *p = *p * 4; print(a);";
        var run = new MemorySimulationService();
        var step = new MemorySimulationService();
        Guid runId = Assert.IsType<Guid>(run.Load(source).Snapshot.ExecutionId);
        Guid stepId = Assert.IsType<Guid>(step.Load(source).Snapshot.ExecutionId);
        Assert.Equal("EXECUTION_ACTIVE", step.Allocate(1).ErrorCode);
        var actual = run.RunBatch(runId);
        for (int index = 0; index < 4; index++) step.Step(stepId);
        var expected = step.GetExecution();
        Assert.Equal(expected.Memory.Bytes, actual.Memory.Bytes);
        Assert.Equal(expected.Output, actual.Output);

        Guid stopId = Assert.IsType<Guid>(step.Load(source).Snapshot.ExecutionId);
        var before = step.Step(stopId);
        var stopped = step.Stop(stopId);
        Assert.Equal(ExecutionStatus.Stopped, stopped.Status);
        Assert.Equal(before.Memory.Bytes, stopped.Memory.Bytes);
        Assert.Equal(ExecutionStatus.Stopped, step.Stop(stopId).Status);
    }

    [Theory]
    [InlineData(96, false, ExecutionStatus.Completed, null)]
    [InlineData(97, false, ExecutionStatus.LimitReached, "STEP_LIMIT")]
    [InlineData(65, true, ExecutionStatus.LimitReached, "OUTPUT_LIMIT")]
    public void EnforcesExecutionAndOutputLimits(int statements, bool print, ExecutionStatus status, string? code)
    {
        var service = new MemorySimulationService();
        string source = string.Concat(Enumerable.Repeat(print ? "print(1);" : "free(NULL);", statements));
        var snapshot = service.Load(source).Snapshot;
        Guid id = Assert.IsType<Guid>(snapshot.ExecutionId);
        while (snapshot.Status is ExecutionStatus.Ready or ExecutionStatus.Paused)
        {
            int previous = snapshot.StatementsExecuted;
            snapshot = service.RunBatch(id);
            Assert.InRange(snapshot.StatementsExecuted - previous, 0, 16);
        }
        Assert.Equal(status, snapshot.Status);
        Assert.Equal(code, snapshot.Diagnostics.FirstOrDefault()?.Code);
        Assert.Equal(print ? 64 : 0, snapshot.Output.Count);
    }

    [Fact]
    public void ConcurrentStepsAndManualMutationsUseOneSessionLock()
    {
        var service = new MemorySimulationService(64);
        var source = string.Concat(Enumerable.Repeat("free(NULL);", 65));
        Guid id = Assert.IsType<Guid>(service.Load(source).Snapshot.ExecutionId);
        var completed = new int[48];
        Parallel.For(0, completed.Length, index =>
        {
            completed[index] = service.Step(id).StatementsExecuted;
            Assert.Equal("EXECUTION_ACTIVE", service.Allocate(1).ErrorCode);
        });

        Assert.Equal(Enumerable.Range(1, completed.Length), completed.Order());
        Assert.Empty(service.GetSnapshot().Allocations);
        Assert.Equal(ExecutionStatus.Stopped, service.Stop(id).Status);
    }

    [Theory]
    [InlineData(64)]
    [InlineData(256)]
    [InlineData(1024)]
    [InlineData(4096)]
    public void LaboratoryExamplesRunAtEachSupportedCapacity(int capacity)
    {
        var service = new MemorySimulationService(capacity);
        AssertExample(service, """char s[] = "Hello, World!"; char c = 'A'; print(s); print(c + 0);""",
            output: "Hello, World!|65");
        AssertExample(service, "int n = 7; int* p = &n; *p = *p + 1; print(n);", output: "8");
        AssertExample(service, """char s[] = "AB"; char* p = malloc(3); p[0] = s[0]; p[1] = s[1]; p[2] = '\0'; print(p); free(p);""",
            output: "AB");
        var retained = AssertExample(service, "char* p = malloc(4); p[0] = 'R'; free(p); p = malloc(4);");
        Assert.Equal((byte)'R', retained.Memory.Bytes[capacity / 4]);
        AssertExample(service, "int* p = malloc(4); *p = 7; free(p); print(*p);", "USE_AFTER_FREE");
        AssertExample(service, "int* p = malloc(4); free(p); free(p);", "DOUBLE_FREE");
        AssertExample(service, "int* p = malloc(4); p[1] = 1;", "ALLOCATION_BOUNDARY");
        AssertExample(service, "int n; print(n);", "UNINITIALIZED_READ");
        var littleEndian = AssertExample(service, "int n = 16909060; print(n);", output: "16909060");
        Assert.Equal(new byte[] { 4, 3, 2, 1 }, littleEndian.Memory.Bytes[^4..]);
        if (capacity != 256) return;
        var fragmented = AssertExample(service,
            "char* a = malloc(32); char* b = malloc(32); char* c = malloc(32); free(a); free(c); a = malloc(80);",
            "HEAP_EXHAUSTED");
        Assert.Equal(96, fragmented.Memory.Statistics.FreeBytes);
        Assert.Equal(64, fragmented.Memory.Statistics.LargestFreeBlock);
    }

    [Fact]
    public void CharacterArraySnapshotIsIndependentAndResetClearsBytes()
    {
        var service = new MemorySimulationService(64);
        var loaded = service.Load("char s[2]; s[0] = 'A'; s[1] = 0; print(s);");
        Guid id = Assert.IsType<Guid>(loaded.Snapshot.ExecutionId);
        var partial = service.Step(id);
        Assert.False(Assert.Single(partial.Variables).IsInitialized);
        Assert.False(Assert.Single(service.Step(id).Variables).IsInitialized);
        var done = service.RunBatch(id);
        var variable = Assert.Single(done.Variables);
        Assert.Equal(("char[2]", "62", "initialized", true, null),
            (variable.Type, variable.Address, variable.Value, variable.IsInitialized, variable.PointerState));
        Assert.Equal("A", Assert.Single(done.Output));
        Assert.Equal(0, partial.Memory.Bytes[62]);
        Assert.Equal(new byte[64], service.Reset().Bytes);
        Assert.Equal(ExecutionStatus.Idle, service.GetExecution().Status);
    }

    [Theory]
    [InlineData(true, true, "OUTPUT_LIMIT")]
    [InlineData(false, true, "UNTERMINATED_STRING")]
    [InlineData(false, false, "UNINITIALIZED_READ")]
    public void OversizedStringPrintRetainsPriorOutputAndValidatesEntireRange(bool terminator, bool initialized,
        string code)
    {
        var service = new MemorySimulationService();
        var payload = string.Concat(Enumerable.Repeat(@"\n", 513));
        string source = initialized
            ? $"char s[{(terminator ? 514 : 513)}] = \"{payload}\"; print(1); print(s);"
            : $"char prefix[] = \"{payload[..1022]}\"; char s[2]; s[0] = 10; print(prefix); print(s);";
        var loaded = service.Load(source);
        Assert.True(loaded.Accepted);
        Guid id = Assert.IsType<Guid>(loaded.Snapshot.ExecutionId);
        var before = service.RunBatch(id);
        Assert.Equal(initialized ? "1" : string.Concat(Enumerable.Repeat(@"\x0A", 511)), Assert.Single(before.Output));
        Assert.Equal(code, Assert.Single(before.Diagnostics).Code);
        Assert.Equal(code == "OUTPUT_LIMIT" ? ExecutionStatus.LimitReached : ExecutionStatus.Faulted, before.Status);
    }

    private static ExecutionSnapshot AssertExample(MemorySimulationService service, string source, string? code = null,
        string output = "")
    {
        var loaded = service.Load(source);
        Assert.True(loaded.Accepted);
        var done = service.RunBatch(Assert.IsType<Guid>(loaded.Snapshot.ExecutionId));
        Assert.Equal(code is null or "HEAP_EXHAUSTED" ? ExecutionStatus.Completed : ExecutionStatus.Faulted, done.Status);
        Assert.Equal(code, done.Diagnostics.SingleOrDefault()?.Code);
        Assert.Equal(output, string.Join('|', done.Output));
        return done;
    }
}
