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
}
