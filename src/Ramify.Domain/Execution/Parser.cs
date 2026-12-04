#nullable enable

using System.Globalization;
using Ramify.Domain.Memory;
using static Ramify.Domain.Execution.Tokenizer;

namespace Ramify.Domain.Execution;

internal sealed class Parser(IReadOnlyList<Token> tokens)
{
    private int _index;
    private Token Current => tokens[_index];
    private Token Take() => tokens[_index++];
    private bool Match(string text) => Current.Text == text;
    private bool Accept(string text)
    {
        if (!Match(text)) return false;
        Take();
        return true;
    }

    internal IReadOnlyList<Statement> Parse()
    {
        var statements = new List<Statement>();
        while (Current.Type != Kind.End)
        {
            if (statements.Count == 128) throw Error("STATEMENT_LIMIT", "Statement limit exceeded.", Current.Span);
            statements.Add(ParseStatement());
        }

        return statements;
    }

    private Statement ParseStatement()
    {
        Location first = Current.Span;
        if (Current.Text is "int" or "char") return ParseDeclaration(first);
        if (Current.Text is "print" or "free" && tokens[_index + 1].Text == "(")
        {
            bool print = Take().Text == "print";
            Expect("(");
            var argument = ParseExpression(1);
            Expect(")");
            return new Builtin(print, argument, first.Through(Expect(";").Span));
        }

        var target = ParseUnary(1);
        Expect("=");
        var value = Initializer();
        return new Assignment(target, value, first.Through(Expect(";").Span));
    }

    private Statement ParseDeclaration(Location first)
    {
        var kind = Take().Text == "int" ? MemoryValueKind.Int32 : MemoryValueKind.Char8;
        var type = new ValueType(kind, Accept("*"));
        Name name = ParseName();
        if (Current.Text == "[" && type == ValueType.Char8) return ParseArray(first, name);
        var initial = Accept("=") ? Initializer() : null;
        return new Declaration(type, name, initial, first.Through(Expect(";").Span));
    }

    private ArrayDeclaration ParseArray(Location first, Name name)
    {
        Expect("[");
        int length = Current.Text == "]" ? 0 : ParseArraySize();
        Expect("]");
        byte[]? initializer = null;
        if (Accept("="))
        {
            if (Current.Type != Kind.String)
                throw Error("TYPE_MISMATCH", "Expected a string initializer.", Current.Span);
            var literal = Take();
            initializer = literal.Bytes!;
            if (length == 0) length = initializer.Length + 1;
            if (initializer.Length > length)
                throw Error("TYPE_MISMATCH", "The string does not fit in the character array.", literal.Span);
        }
        if (length == 0)
            throw Error("INVALID_SYNTAX", "An inferred array size requires an initializer.", Current.Span);
        return new(name, length, initializer, first.Through(Expect(";").Span));
    }

    private int ParseArraySize()
    {
        var token = Current;
        if (token.Type != Kind.Number ||
            !int.TryParse(token.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int length) || length == 0)
            throw Error("INVALID_LITERAL", "Array size must be a positive Int32 literal.", token.Span);
        Take();
        return length;
    }

    private Expression Initializer()
    {
        if (!Match("malloc")) return ParseExpression(1);
        var first = Take().Span;
        Expect("(");
        var size = ParseExpression(1);
        return Bound(new Malloc(size, first.Through(Expect(")").Span)));
    }

    private Expression ParseExpression(int nesting, int minimum = 1)
    {
        var left = ParseUnary(nesting);
        while (Precedence(Current.Text) >= minimum)
        {
            var op = Take();
            var right = ParseExpression(nesting, Precedence(op.Text) + 1);
            left = Bound(new Binary(op.Text, left, right, left.Span.Through(right.Span)));
        }
        return left;
    }

    private Expression ParseUnary(int nesting)
    {
        if (nesting > 32) throw Error("NESTING_LIMIT", "Expression nesting limit exceeded.", Current.Span);
        if (Current.Text is "+" or "-" or "*" or "&")
        {
            var op = Take();
            if (op.Text == "-" && Current.Type == Kind.Number && Current.Text.TrimStart('0') == "2147483648")
                return new Number(int.MinValue, op.Span.Through(Take().Span));
            var operand = ParseUnary(nesting + 1);
            return Bound(new Unary(op.Text, operand, op.Span.Through(operand.Span)));
        }

        var value = ParsePrimary(nesting);
        while (Accept("["))
        {
            var index = ParseExpression(nesting + 1);
            var span = value.Span.Through(Expect("]").Span);
            value = Bound(new Unary("*", new Binary("index", value, index, span), span));
        }
        return value;
    }

    private Expression ParsePrimary(int nesting)
    {
        if (Accept("("))
        {
            var expression = ParseExpression(nesting + 1);
            Expect(")");
            return expression;
        }
        if (Match("NULL")) return new NullValue(Take().Span);
        if (Current.Type == Kind.Character)
        {
            var literal = Take();
            return new Character(literal.Bytes![0], literal.Span);
        }
        if (Current.Type != Kind.Number) return ParseName();
        var token = Take();
        if (!int.TryParse(token.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int value))
            throw Error("INVALID_LITERAL", "Integer literal is outside the Int32 range.", token.Span);
        return new Number(value, token.Span, value == 0);
    }

    private Name ParseName()
    {
        var token = Current;
        if (token.Type != Kind.Identifier)
            throw Error("INVALID_SYNTAX", "Expected a name or expression.", token.Span);
        if (token.Text is "int" or "char" or "malloc" or "free" or "print" or "NULL" or
            "if" or "else" or "return" or "for" or "while" or "do" or "static" or "void" or "struct")
            throw Error("UNSUPPORTED_SYNTAX", "Reserved or unsupported name.", token.Span);
        Take();
        return new Name(token.Text, token.Span);
    }

    private Token Expect(string token) => Match(token) ? Take() :
        throw Error("INVALID_SYNTAX", $"Expected '{token}'.", Current.Span);

    private static Expression Bound(Expression expression) => expression.Depth <= 32 ? expression :
        throw Error("NESTING_LIMIT", "Expression depth limit exceeded.", expression.Span);

    private static int Precedence(string token) => token switch { "+" or "-" => 1, "*" or "/" or "%" => 2, _ => 0 };
    private static ProgramFault Error(string code, string message, Location span) => new(code, message, span);
}
