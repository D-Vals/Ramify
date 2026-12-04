#nullable enable

using Ramify.Domain.Allocation;
using Ramify.Domain.Allocation.Strategies;
using Ramify.Domain.Execution;
using Ramify.Domain.Memory;

namespace Ramify.Domain.Tests.Memory;

public sealed class InterpreterTests
{
    [Theory]
    [InlineData(64)]
    [InlineData(256)]
    [InlineData(1024)]
    [InlineData(4096)]
    public void ExampleRetainsBytesAndLeavesStaleAliasAtEveryCapacity(int capacity)
    {
        var (engine, physical, heap) = Prepare("int *numbers = malloc(16); numbers[0] = 42; numbers[1] = 25; print(numbers[0] + numbers[1]); free(numbers);", capacity);
        engine.Advance(16);
        Assert.Equal(ProgramState.Completed, engine.State);
        Assert.Equal("67", Assert.Single(engine.Output));
        Assert.Empty(heap.Allocations);
        Assert.Equal("STALE", Assert.Single(engine.Variables()).PointerState);
        Assert.Equal(new byte[] { 42, 0, 0, 0, 25, 0, 0, 0 }, physical.ReadBytes((ulong)capacity / 4, 8));
    }

    [Theory]
    [InlineData("int x = 2147483647 + 1;", "INTEGER_OVERFLOW")]
    [InlineData("int x = 1 / 0;", "DIVIDE_BY_ZERO")]
    [InlineData("int *p = NULL; int *q = &*p;", "NULL_DEREFERENCE")]
    [InlineData("int *p = NULL; int *q = &p[0];", "NULL_POINTER_ARITHMETIC")]
    [InlineData("int *p = malloc(4); int *q = &p[1];", "ALLOCATION_BOUNDARY")]
    [InlineData("int *p = malloc(4); free(p); int *q = &p[0];", "USE_AFTER_FREE")]
    [InlineData("int *p = malloc(4); free(p); free(p);", "DOUBLE_FREE")]
    [InlineData("char *p = malloc(1); int *q = malloc(4); *q = 1;", "INVALID_ALIGNMENT")]
    [InlineData("int *p = malloc(4); print(*p);", "UNINITIALIZED_READ")]
    public void ReportsStrictFaults(string source, string code)
    {
        var (engine, _, _) = Prepare(source, 64);
        engine.Advance(16);
        Assert.Equal(ProgramState.Faulted, engine.State);
        Assert.Equal(code, Assert.Single(engine.Notices).Code);
    }

    [Theory]
    [InlineData("int *p = malloc(4); int *bad = malloc(0);", "INVALID_ALLOCATION_SIZE")]
    [InlineData("int *p = malloc(4); p = malloc(1 / 0);", "DIVIDE_BY_ZERO")]
    [InlineData("int *p = malloc(4); int *q = NULL; int *bad = malloc(4);", "STACK_EXHAUSTED")]
    public void FailingMallocLeavesBytesAndHeapIdentityUntouched(string source, string code)
    {
        var (engine, physical, heap) = Prepare(source, 64);
        engine.Advance(code == "STACK_EXHAUSTED" ? 2 : 1);
        var before = physical.ReadBytes(0, 64);
        var symbols = engine.Variables().ToArray();
        engine.Advance(1);
        Assert.Equal(code, Assert.Single(engine.Notices).Code);
        Assert.Equal(symbols, engine.Variables());
        Assert.Equal(before, physical.ReadBytes(0, 64));
        Assert.Single(heap.Allocations);
        Assert.Equal(2UL, heap.Allocate(1)?.Id);
    }

    [Fact]
    public void AddressFormationDoesNotReadOrInitializeItsTarget()
    {
        var (engine, _, _) = Prepare("int x; int *p = &x; int *q = &p[0]; print(x);", 256);
        engine.Advance(3);
        Assert.Equal(ProgramState.Paused, engine.State);
        Assert.Null(engine.Variables().Single(variable => variable.Name == "x").Value);
        Assert.Single(engine.Events, item => item.Kind == AccessKind.Read);
        engine.Advance(1);
        Assert.Equal("UNINITIALIZED_READ", Assert.Single(engine.Notices).Code);
    }

    [Fact]
    public void BoundedEventsDoNotDiscardCommittedWritesOrTerminalDiagnostics()
    {
        var expression = string.Join("+", Enumerable.Repeat("a", 12));
        var source = "int a = 1;" + string.Concat(Enumerable.Repeat($"a = {expression};", 7)) + "print(1/0);";
        var (engine, _, _) = Prepare(source, 64);
        engine.Advance(16);

        Assert.Equal(64, engine.Events.Count);
        Assert.True(engine.EventsTruncated);
        Assert.Equal("35831808", Assert.Single(engine.Variables()).Value);
        Assert.Equal("DIVIDE_BY_ZERO", Assert.Single(engine.Notices).Code);
        Assert.Equal(8, engine.Completed);
    }

    private static (Interpreter Engine, PhysicalMemory Physical, HeapAllocator Heap) Prepare(string source, int capacity)
    {
        var program = new Parser(Tokenizer.Scan(source)).Parse();
        new SemanticValidator().Validate(program);
        int unit = capacity / 16;
        var layout = new MemoryLayout(capacity, [
            new(MemoryRegionType.Reserved, 0, unit), new(MemoryRegionType.Static, (ulong)unit, unit * 3),
            new(MemoryRegionType.Heap, (ulong)(unit * 4), unit * 8), new(MemoryRegionType.Stack, (ulong)(unit * 12), unit * 4)
        ]);
        var physical = new PhysicalMemory(capacity);
        var heap = new HeapAllocator(layout, new FirstFitStrategy());
        return (new Interpreter(new TypedMemory(physical, layout, heap), program), physical, heap);
    }
}
