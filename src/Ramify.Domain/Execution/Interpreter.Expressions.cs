#nullable enable

using Ramify.Domain.Memory;

namespace Ramify.Domain.Execution;

internal sealed partial class Interpreter
{
    private MemoryValue Evaluate(Expression expression) => expression switch
    {
        Number number => MemoryValue.FromInt32(number.Value),
        Character character => MemoryValue.FromChar8(character.Value),
        Name name when _symbols[name.Text].Type.IsArray => MemoryValue.FromPointer(_symbols[name.Text].Address),
        Name or Unary { Operator: "*" } => Read(Resolve(expression).Address, expression.Span),
        Unary { Operator: "&" } address => MemoryValue.FromPointer(Resolve(address.Operand).Address),
        Unary unary => EvaluateUnary(unary),
        Binary binary => EvaluateBinary(binary),
        _ => throw new InvalidOperationException("Expression was not validated.")
    };

    private Slot Resolve(Expression expression)
    {
        var slot = expression switch
        {
            Name name => _symbols[name.Text],
            Unary { Operator: "*" } unary => Dereference(unary),
            _ => throw new InvalidOperationException("Target was not validated.")
        };
        if (memory.ValidateAddress(slot.Address) is { } fault) throw Fault(fault, expression.Span);
        return slot;
    }

    private Slot Dereference(Unary unary)
    {
        var pointer = Evaluate(unary.Operand).Pointer!;
        return new(pointer, new(pointer.ElementKind));
    }

    private MemoryValue Read(MemoryPointer address, Location span)
    {
        var read = memory.Read(address);
        if (read.Fault is { } fault) throw Fault(fault, span);
        Event(new(AccessKind.Read, address.Address, TypedMemory.Size(address.ElementKind), HeapId(address), span));
        return read.Value!;
    }

    private void Store(MemoryPointer address, MemoryValue value, Location span)
    {
        if (memory.Write(address, value) is { } fault) throw Fault(fault, span);
        Event(new(AccessKind.Write, address.Address, TypedMemory.Size(address.ElementKind), HeapId(address), span));
    }

    private static ulong? HeapId(MemoryPointer address) =>
        address.Region == MemoryRegionType.Heap ? address.ObjectId : null;

    private MemoryValue EvaluateUnary(Unary unary)
    {
        int value = Evaluate(unary.Operand).Scalar!.Value;
        if (unary.Operator == "-" && value == int.MinValue) throw Overflow(unary.Span);
        return MemoryValue.FromInt32(unary.Operator == "-" ? -value : value);
    }

    private MemoryValue EvaluateBinary(Binary binary)
    {
        var left = Evaluate(binary.Left);
        var right = Evaluate(binary.Right);
        if (left.Pointer is { } pointer)
        {
            long offset = right.Scalar!.Value;
            return Offset(pointer, binary.Operator == "-" ? -offset : offset, binary.Span);
        }
        if (right.Pointer is { } target) return Offset(target, left.Scalar!.Value, binary.Span);

        return MemoryValue.FromInt32(Arithmetic(binary, left.Scalar!.Value, right.Scalar!.Value));
    }

    private MemoryValue Offset(MemoryPointer pointer, long count, Location span)
    {
        var result = memory.Offset(pointer, count);
        if (result.Fault is { } fault) throw Fault(fault, span);
        return MemoryValue.FromPointer(result.Value!);
    }

    private static int Arithmetic(Binary operation, int left, int right)
    {
        if (operation.Operator is "/" or "%")
        {
            if (right == 0) throw new ProgramFault("DIVIDE_BY_ZERO", "Cannot divide by zero.", operation.Span);
            if (left == int.MinValue && right == -1) throw Overflow(operation.Span);
        }
        long value = operation.Operator switch
        {
            "+" => (long)left + right,
            "-" => (long)left - right,
            "*" => (long)left * right,
            "/" => left / right,
            "%" => left % right,
            _ => throw new InvalidOperationException("Operator was not validated.")
        };
        if (value is < int.MinValue or > int.MaxValue) throw Overflow(operation.Span);
        return (int)value;
    }

    private static ProgramFault Overflow(Location span) =>
        new("INTEGER_OVERFLOW", "The value is outside the allowed integer range.", span);
}
