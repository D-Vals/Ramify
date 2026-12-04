#nullable enable

using Ramify.Domain.Memory;

namespace Ramify.Domain.Execution;

internal readonly record struct Location(int Offset, int Length, int Line, int Column)
{
    internal Location Through(Location end) => this with { Length = end.Offset + end.Length - Offset };
}

internal sealed class ProgramFault(string code, string message, Location location, MemoryFault? memory = null)
    : Exception(message)
{
    internal string Code { get; } = code;
    internal Location Location { get; } = location;
    internal MemoryFault? Memory { get; } = memory;
}

internal readonly record struct ValueType(MemoryValueKind Element, bool IsPointer = false, int ArrayLength = 0)
{
    internal static ValueType Int32 => new(MemoryValueKind.Int32);
    internal static ValueType Char8 => new(MemoryValueKind.Char8);
    internal MemoryValueKind Slot => IsPointer ? MemoryValueKind.Pointer64 : Element;
    internal bool IsArray => ArrayLength != 0;
    public override string ToString() => IsArray ? FormattableString.Invariant($"char[{ArrayLength}]") :
        (Element == MemoryValueKind.Char8 ? "char" : "int") + (IsPointer ? "*" : "");
}

internal abstract record Expression(Location Span, int Depth);
internal sealed record Number(int Value, Location At, bool IsZeroLiteral = false) : Expression(At, 1);
internal sealed record Character(byte Value, Location At) : Expression(At, 1);
internal sealed record NullValue(Location At) : Expression(At, 1);
internal sealed record Name(string Text, Location At) : Expression(At, 1);
internal sealed record Unary(string Operator, Expression Operand, Location At) : Expression(At, Operand.Depth + 1);
internal sealed record Binary(string Operator, Expression Left, Expression Right, Location At)
    : Expression(At, Math.Max(Left.Depth, Right.Depth) + 1);
internal sealed record Malloc(Expression Size, Location At) : Expression(At, Size.Depth + 1);

internal abstract record Statement(Location Span);
internal sealed record Declaration(ValueType Type, Name Name, Expression? Initializer, Location At) : Statement(At);
internal sealed record ArrayDeclaration(Name Name, int Length, byte[]? Initializer, Location At) : Statement(At);
internal sealed record Assignment(Expression Target, Expression Value, Location At) : Statement(At);
internal sealed record Builtin(bool Print, Expression Argument, Location At) : Statement(At);
