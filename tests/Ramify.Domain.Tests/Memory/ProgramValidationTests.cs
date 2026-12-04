#nullable enable

using Ramify.Domain.Execution;

namespace Ramify.Domain.Tests.Memory;

public sealed class ProgramValidationTests
{
    [Fact]
    public void ValidatesTheWholeEditorExampleAndPrecedence()
    {
        var statements = Parse("/* start */ int *p = malloc(16); p[0] = 2 + 3 * 4; // next\r\nprint(p[0]); free(p);");
        Assert.Equal(4, statements.Count);
        var expression = Assert.IsType<Binary>(Assert.IsType<Assignment>(statements[1]).Value);
        Assert.Equal("+", expression.Operator);
        Assert.Equal("*", Assert.IsType<Binary>(expression.Right).Operator);
        Assert.Equal(2, statements[2].Span.Line);
    }

    [Theory]
    [InlineData("int x; print(y);", "UNKNOWN_SYMBOL")]
    [InlineData("int x; int x;", "DUPLICATE_SYMBOL")]
    [InlineData("int x = 2147483648;", "INVALID_LITERAL")]
    [InlineData("int x = -2147483648; /*", "INVALID_SYNTAX")]
    [InlineData("int *p; print(0[p]);", "TYPE_MISMATCH")]
    [InlineData("int *p; int x = &p;", "TYPE_MISMATCH")]
    [InlineData("int x = malloc(4);", "TYPE_MISMATCH")]
    [InlineData("#include", "UNSUPPORTED_SYNTAX")]
    public void RejectsInvalidProgramsBeforeExecution(string source, string code)
    {
        Assert.Equal(code, Assert.Throws<ProgramFault>(() => Parse(source)).Code);
    }

    [Fact]
    public void BoundsDeepExpressionsAndSourceLength()
    {
        Assert.Equal("NESTING_LIMIT", Assert.Throws<ProgramFault>(() => Parse($"print({new string('-', 33)}1);")).Code);
        Assert.Equal("SOURCE_LIMIT", Assert.Throws<ProgramFault>(() => Parse(new string(' ', 8193))).Code);
    }

    [Fact]
    public void BoundsTokensStatementsAndDeclarationsIndependently()
    {
        var manyTokens = string.Concat(Enumerable.Repeat("print(1+2+3+4+5+6+7+8+9+10);", 100));
        var manyStatements = string.Concat(Enumerable.Repeat("free(NULL);", 129));
        var manySymbols = string.Concat(Enumerable.Range(0, 65).Select(index => $"int s{index};"));
        Assert.Equal("TOKEN_LIMIT", Assert.Throws<ProgramFault>(() => Parse(manyTokens)).Code);
        Assert.Equal("STATEMENT_LIMIT", Assert.Throws<ProgramFault>(() => Parse(manyStatements)).Code);
        Assert.Equal("SYMBOL_LIMIT", Assert.Throws<ProgramFault>(() => Parse(manySymbols)).Code);
    }

    private static IReadOnlyList<Statement> Parse(string source)
    {
        var result = new Parser(Tokenizer.Scan(source)).Parse();
        new SemanticValidator().Validate(result);
        return result;
    }
}
