#nullable enable

using System.Globalization;
using System.Text;
using Ramify.Domain.Memory;

namespace Ramify.Domain.Execution;

internal enum ProgramState { Ready, Paused, Completed, Faulted, Stopped, LimitReached }
internal enum AccessKind { Read, Write, Allocate, Release, Fault }

internal sealed record AccessEvent(AccessKind Kind, ulong? Address, int? Length, ulong? Id, Location Span);
internal sealed record ProgramNotice(string Code, bool Warning, string Message, Location Span, MemoryFault? Memory = null);
internal sealed record Variable(string Name, string Type, ulong Address, string? Value, string? PointerState);
internal sealed record Slot(MemoryPointer Address, ValueType Type);

internal sealed partial class Interpreter(TypedMemory memory, IReadOnlyList<Statement> statements)
{
    private readonly Dictionary<string, Slot> _symbols = new(StringComparer.Ordinal);
    private readonly List<string> _output = [];
    private readonly List<ProgramNotice> _notices = [];
    private readonly List<AccessEvent> _events = [];
    private int _outputBytes;
    internal ProgramState State { get; private set; } = ProgramState.Ready;
    internal int Completed { get; private set; }
    internal Location? Current { get; private set; }
    internal Location? Next => Active && Completed < statements.Count ? statements[Completed].Span : null;
    internal bool Active => State is ProgramState.Ready or ProgramState.Paused;
    internal IReadOnlyList<string> Output => _output;
    internal IReadOnlyList<ProgramNotice> Notices => _notices;
    internal IReadOnlyList<AccessEvent> Events => _events;
    internal bool EventsTruncated { get; private set; }

    internal void Advance(int count)
    {
        ClearEvents();
        State = ProgramState.Paused;
        for (int index = 0; index < count && Completed < statements.Count; index++)
        {
            Statement statement = statements[Completed];
            Current = statement.Span;
            if (Completed == 96)
            {
                Limit("STEP_LIMIT", "Execution step limit exceeded.", statement.Span);
                return;
            }
            try
            {
                Execute(statement);
                Completed++;
            }
            catch (ProgramFault fault)
            {
                ReportFault(fault);
                return;
            }
        }

        if (Completed == statements.Count) State = ProgramState.Completed;
    }

    internal void Stop()
    {
        if (!Active) return;
        ClearEvents();
        State = ProgramState.Stopped;
    }

    private void ClearEvents()
    {
        _events.Clear();
        EventsTruncated = false;
    }

    private void ReportFault(ProgramFault fault)
    {
        if (fault.Code == "OUTPUT_LIMIT")
        {
            Limit(fault.Code, fault.Message, fault.Location);
            return;
        }
        State = ProgramState.Faulted;
        _notices.Add(new(fault.Code, false, fault.Message, fault.Location, fault.Memory));
        if (fault.Memory is { } access) Event(new(AccessKind.Fault, access.Address, access.Length, null, fault.Location));
    }

    private void Limit(string code, string message, Location span)
    {
        State = ProgramState.LimitReached;
        _notices.Add(new(code, false, message, span));
    }

    private void Execute(Statement statement)
    {
        switch (statement)
        {
            case Declaration declaration:
                Declare(declaration);
                break;
            case ArrayDeclaration array:
                DeclareArray(array);
                break;
            case Assignment assignment:
                var target = Resolve(assignment.Target);
                Store(target.Address, Initialize(target.Type, assignment.Value), assignment.Target.Span);
                break;
            case Builtin builtin:
                ExecuteBuiltin(builtin);
                break;
        }
    }

    private void DeclareArray(ArrayDeclaration array)
    {
        var allocated = memory.AllocateCharacterArray(array.Length, array.Initializer);
        if (allocated.Fault is { } fault) throw Fault(fault, array.Name.Span);
        var address = allocated.Value!;
        _symbols.Add(array.Name.Text, new(address, ValueType.Char8 with { ArrayLength = array.Length }));
        Event(new(AccessKind.Allocate, address.Address, array.Length, null, array.Name.Span));
        if (array.Initializer is not null)
            Event(new(AccessKind.Write, address.Address, array.Length, null, array.Name.Span));
    }

    private void Declare(Declaration declaration)
    {
        if (!memory.StackFits(declaration.Type.Slot))
            throw Fault(new(MemoryFaultCode.StackExhausted, null, TypedMemory.Size(declaration.Type.Slot)), declaration.Name.Span);

        var initial = declaration.Initializer is { } expression ? Initialize(declaration.Type, expression) : null;
        var address = memory.AllocateStack(declaration.Type.Slot).Value!;
        _symbols.Add(declaration.Name.Text, new(address, declaration.Type));
        Event(new(AccessKind.Allocate, address.Address, TypedMemory.Size(address.ElementKind), null, declaration.Name.Span));
        if (initial is not null) Store(address, initial, declaration.Name.Span);
    }

    private MemoryValue Initialize(ValueType type, Expression expression)
    {
        if (expression is Malloc malloc)
        {
            int bytes = Evaluate(malloc.Size).Scalar!.Value;
            var allocated = memory.AllocateHeap(bytes, type.Element);
            if (allocated.Fault?.Code == MemoryFaultCode.HeapExhausted)
            {
                if (_notices.Count < 15)
                    _notices.Add(new("HEAP_EXHAUSTED", true, "No contiguous heap block is large enough.", malloc.Span, allocated.Fault));
                return MemoryValue.FromPointer(MemoryPointer.Null(type.Element));
            }
            if (allocated.Fault is { } fault) throw Fault(fault, malloc.Span);
            var pointer = allocated.Value!;
            Event(new(AccessKind.Allocate, pointer.Address, bytes, pointer.ObjectId, malloc.Span));
            return MemoryValue.FromPointer(pointer);
        }

        if (type.IsPointer && SemanticValidator.IsNull(expression))
            return MemoryValue.FromPointer(MemoryPointer.Null(type.Element));
        var value = Evaluate(expression);
        if (type.IsPointer) return value;
        int scalar = value.Scalar!.Value;
        if (type.Element == MemoryValueKind.Int32) return MemoryValue.FromInt32(scalar);
        if (scalar is < 0 or > 255) throw Overflow(expression.Span);
        return MemoryValue.FromChar8((byte)scalar);
    }

    private void ExecuteBuiltin(Builtin builtin)
    {
        if (builtin.Print)
        {
            Print(builtin);
            return;
        }
        if (SemanticValidator.IsNull(builtin.Argument)) return;
        var pointer = Evaluate(builtin.Argument).Pointer!;
        int? length = memory.HeapLength(pointer);
        if (memory.Free(pointer) is { } fault) throw Fault(fault, builtin.Argument.Span);
        if (!pointer.IsNull) Event(new(AccessKind.Release, pointer.Address, length, pointer.ObjectId, builtin.Span));
    }

    private void Print(Builtin builtin)
    {
        var argument = Evaluate(builtin.Argument);
        int budget = _output.Count == 64 ? -1 : 2048 - _outputBytes - 1;
        string? output = argument switch
        {
            { Pointer: { ElementKind: MemoryValueKind.Char8 } pointer } => ReadString(pointer, budget, builtin.Argument.Span),
            { Kind: MemoryValueKind.Char8 } => FormatCharacter(argument.Scalar!.Value),
            _ => Format(argument)
        };
        if (output is null || output.Length > budget)
            throw new ProgramFault("OUTPUT_LIMIT", "Printed output limit exceeded.", builtin.Span);
        _outputBytes += output.Length + 1;
        _output.Add(output);
    }

    private string? ReadString(MemoryPointer pointer, int budget, Location span)
    {
        if (memory.GetCharacterCount(pointer, out int count) is { } fault) throw Fault(fault, span);
        StringBuilder? output = budget >= 0 ? new() : null;
        for (int index = 0; index < count; index++)
        {
            var address = index == 0 ? pointer : Offset(pointer, index, span).Pointer!;
            int value = Read(address, span).Scalar!.Value;
            if (value == 0) return output?.ToString();
            if (output is null) continue;
            int width = IsPrintableAscii(value) ? 1 : 4;
            if (width > budget - output.Length) output = null;
            else if (width == 1) output.Append((char)value);
            else output.Append(FormatCharacter(value));
        }
        throw new ProgramFault("UNTERMINATED_STRING", "The object ends before a null terminator.", span);
    }

    private static bool IsPrintableAscii(int value) => value is >= 0x20 and <= 0x7E;

    private static string FormatCharacter(int value) => IsPrintableAscii(value) ? ((char)value).ToString() :
        @"\x" + value.ToString("X2", CultureInfo.InvariantCulture);

    internal IEnumerable<Variable> Variables()
    {
        foreach (var (name, slot) in _symbols)
        {
            if (slot.Type.IsArray)
            {
                string? summary = memory.IsArrayInitialized(slot.Address, slot.Type.ArrayLength) ? "initialized" : null;
                yield return new Variable(name, slot.Type.ToString(), slot.Address.Address, summary, null);
                continue;
            }
            var value = memory.Read(slot.Address).Value;
            string? pointerState = value?.Pointer is { } pointer
                ? pointer.IsNull ? "NULL" : memory.IsLive(pointer) ? "LIVE" : "STALE"
                : null;
            yield return new Variable(name, slot.Type.ToString(), slot.Address.Address,
                value is null ? null : Format(value), pointerState);
        }
    }

    private void Event(AccessEvent item)
    {
        if (_events.Count < 64) _events.Add(item);
        else EventsTruncated = true;
    }

    private static string Format(MemoryValue value) => value.Pointer is { } pointer
        ? "0x" + pointer.Address.ToString("X", CultureInfo.InvariantCulture)
        : value.Scalar!.Value.ToString(CultureInfo.InvariantCulture);

    private static ProgramFault Fault(MemoryFault fault, Location span)
    {
        string name = fault.Code.ToString();
        string code = string.Concat(name.Select((character, index) =>
            (index > 0 && char.IsUpper(character) ? "_" : "") + char.ToUpperInvariant(character)));
        string message = fault.Code switch
        {
            MemoryFaultCode.NullDereference => "Cannot read or write through a null pointer.",
            MemoryFaultCode.NullPointerArithmetic => "Cannot offset a null pointer.",
            MemoryFaultCode.UseAfterFree => "The pointer refers to a released allocation.",
            MemoryFaultCode.DoubleFree => "The allocation has already been released.",
            MemoryFaultCode.InvalidFree => "Only a live heap base pointer can be released.",
            MemoryFaultCode.InvalidAlignment => "The address is not aligned for this type.",
            MemoryFaultCode.UninitializedRead => "The requested value has not been initialized.",
            MemoryFaultCode.StackExhausted => "Not enough stack space for the variable.",
            MemoryFaultCode.InvalidAllocationSize => "The allocation size must be positive.",
            MemoryFaultCode.AllocationBoundary => "The address or range crosses the allocation boundary.",
            MemoryFaultCode.PhysicalOutOfBounds => "The range is outside physical memory.",
            MemoryFaultCode.RegionProtection => "The range crosses or accesses a protected region.",
            _ => "The pointer does not have valid provenance for this access."
        };
        return new ProgramFault(code, message, span, fault);
    }
}
