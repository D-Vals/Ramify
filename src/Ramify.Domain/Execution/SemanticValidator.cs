#nullable enable

namespace Ramify.Domain.Execution;

internal sealed class SemanticValidator
{
    private readonly Dictionary<string, ValueType> _names = new(StringComparer.Ordinal);

    internal void Validate(IReadOnlyList<Statement> statements)
    {
        foreach (var statement in statements) ValidateStatement(statement);
    }

    private void ValidateStatement(Statement statement)
    {
        switch (statement)
        {
            case Declaration declaration:
                Declare(declaration.Name, declaration.Type, declaration.Span, declaration.Initializer);
                break;
            case ArrayDeclaration array:
                Declare(array.Name, ValueType.Char8 with { ArrayLength = array.Length }, array.Span);
                break;
            case Assignment assignment:
                CheckAssignment(LValue(assignment.Target), assignment.Value, assignment.Target is Name);
                break;
            case Builtin builtin:
                if (!builtin.Print && IsNull(builtin.Argument)) break;
                var type = Type(builtin.Argument);
                if (!builtin.Print && !type.IsPointer) throw Mismatch(builtin.Argument);
                break;
        }
    }

    private void Declare(Name name, ValueType type, Location span, Expression? initializer = null)
    {
        if (_names.ContainsKey(name.Text))
            throw new ProgramFault("DUPLICATE_SYMBOL", "The variable is already declared.", name.Span);
        if (_names.Count == 64) throw new ProgramFault("SYMBOL_LIMIT", "Symbol limit exceeded.", span);
        if (initializer is not null) CheckAssignment(type, initializer, true);
        _names.Add(name.Text, type);
    }

    private void CheckAssignment(ValueType target, Expression value, bool named)
    {
        if (target.IsPointer && IsNull(value)) return;
        if (value is Malloc malloc)
        {
            if (!named || !target.IsPointer || Type(malloc.Size).IsPointer) throw Mismatch(value);
            return;
        }

        var actual = Type(value);
        if (target.IsPointer ? actual != target : actual.IsPointer) throw Mismatch(value);
    }

    private ValueType Type(Expression value) => value switch
    {
        Number => ValueType.Int32,
        Character => ValueType.Char8,
        Name name => Decay(NamedType(name)),
        Unary unary => UnaryType(unary),
        Binary binary => BinaryType(binary),
        _ => throw Mismatch(value)
    };

    private ValueType NamedType(Name name) => _names.TryGetValue(name.Text, out var type) ? type :
        throw new ProgramFault("UNKNOWN_SYMBOL", "The variable has not been declared.", name.Span);

    private static ValueType Decay(ValueType type) => type.IsArray ? ValueType.Char8 with { IsPointer = true } : type;

    private ValueType LValue(Expression expression)
    {
        var type = expression switch
        {
            Name name => NamedType(name),
            Unary { Operator: "*" } => Type(expression),
            _ => throw Mismatch(expression)
        };
        return !type.IsArray ? type : throw Mismatch(expression);
    }

    private ValueType UnaryType(Unary unary)
    {
        var operand = unary.Operator == "&" ? LValue(unary.Operand) : Type(unary.Operand);
        return unary.Operator switch
        {
            "&" when !operand.IsPointer => operand with { IsPointer = true },
            "*" when operand.IsPointer => operand with { IsPointer = false },
            "+" or "-" when !operand.IsPointer => ValueType.Int32,
            _ => throw Mismatch(unary)
        };
    }

    private ValueType BinaryType(Binary binary)
    {
        var left = Type(binary.Left);
        var right = Type(binary.Right);
        if (binary.Operator == "index")
            return left.IsPointer && !right.IsPointer ? left : throw Mismatch(binary);
        if (!left.IsPointer && !right.IsPointer) return ValueType.Int32;
        if (left.IsPointer && !right.IsPointer && binary.Operator is "+" or "-") return left;
        if (!left.IsPointer && right.IsPointer && binary.Operator == "+") return right;
        throw Mismatch(binary);
    }

    internal static bool IsNull(Expression value) => value is NullValue or Number { IsZeroLiteral: true };
    private static ProgramFault Mismatch(Expression expression) =>
        new("TYPE_MISMATCH", "The expression is incompatible with this operation.", expression.Span);
}
