#nullable enable

namespace Ramify.Domain.Execution;

internal static class Tokenizer
{
    internal const int MaximumSourceLength = 8192;
    internal enum Kind { Symbol, Identifier, Number, Character, String, End }
    internal readonly record struct Token(Kind Type, string Text, Location Span, byte[]? Bytes = null);

    internal static IReadOnlyList<Token> Scan(string source)
    {
        var scanner = new Scanner(source);
        var tokens = new List<Token>();
        if (source.Length > MaximumSourceLength)
            throw new ProgramFault("SOURCE_LIMIT", "Source exceeds 8192 characters.", scanner.At());
        while (!scanner.AtEnd)
        {
            if (scanner.SkipTrivia()) continue;
            if (tokens.Count == 2048)
                throw new ProgramFault("TOKEN_LIMIT", "Token limit exceeded.", scanner.At());
            tokens.Add(scanner.Read());
        }

        tokens.Add(new Token(Kind.End, "", scanner.At()));
        return tokens;
    }

    private sealed class Scanner(string source)
    {
        private int _offset;
        private int _line = 1;
        private int _column = 1;

        internal bool AtEnd => _offset == source.Length;
        private char Current => source[_offset];
        internal Location At() => new(_offset, AtEnd ? 0 : 1, _line, _column);
        private bool Starts(string text) => source.AsSpan(_offset).StartsWith(text, StringComparison.Ordinal);

        internal bool SkipTrivia()
        {
            if (char.IsWhiteSpace(Current))
            {
                Advance();
                return true;
            }
            if (Starts("//"))
            {
                while (!AtEnd && Current is not ('\r' or '\n')) Advance();
                return true;
            }
            if (!Starts("/*")) return false;
            var start = At() with { Length = 2 };
            Advance();
            Advance();
            while (!AtEnd && !Starts("*/")) Advance();
            if (AtEnd) throw new ProgramFault("INVALID_SYNTAX", "Unterminated block comment.", start);
            Advance();
            Advance();
            return true;
        }

        internal Token Read()
        {
            Location start = At();
            if (Current is '\'' or '"') return ReadLiteral(start);
            Kind kind;
            if (IsLetter(Current))
            {
                kind = Kind.Identifier;
                do { Advance(); } while (!AtEnd && (IsLetter(Current) || char.IsAsciiDigit(Current)));
                if (_offset - start.Offset > 32)
                    throw new ProgramFault("INVALID_SYNTAX", "Identifier exceeds 32 characters.", Span(start));
            }
            else if (char.IsAsciiDigit(Current))
            {
                kind = Kind.Number;
                do { Advance(); } while (!AtEnd && char.IsAsciiDigit(Current));
            }
            else
            {
                if (!";=()+-*/%&[]".Contains(Current))
                    throw new ProgramFault("UNSUPPORTED_SYNTAX", "Unsupported token.", start);
                kind = Kind.Symbol;
                Advance();
            }

            return new(kind, source[start.Offset.._offset], Span(start));
        }

        private Token ReadLiteral(Location start)
        {
            char quote = Current;
            var bytes = new List<byte>();
            Advance();
            while (!AtEnd && Current != quote)
            {
                if (quote == '\'' && bytes.Count == 1) throw InvalidLiteral(start);
                if (Current is < ' ' or > '~') throw InvalidLiteral(At());
                if (Current == '\\') bytes.Add(ReadEscape());
                else
                {
                    bytes.Add((byte)Current);
                    Advance();
                }
            }

            if (AtEnd || (quote == '\'' && bytes.Count == 0)) throw InvalidLiteral(start);
            Advance();
            return new(quote == '\'' ? Kind.Character : Kind.String,
                source[start.Offset.._offset], Span(start), bytes.ToArray());
        }

        private byte ReadEscape()
        {
            Location start = At();
            Advance();
            if (AtEnd) throw InvalidLiteral(start);
            byte value = Current switch
            {
                '\\' or '\'' or '"' => (byte)Current,
                '0' => 0,
                'n' => (byte)'\n',
                'r' => (byte)'\r',
                't' => (byte)'\t',
                _ => throw InvalidLiteral(start.Through(At()))
            };
            Advance();
            if (value == 0 && !AtEnd && Current is >= '0' and <= '7') throw InvalidLiteral(start.Through(At()));
            return value;
        }

        private static ProgramFault InvalidLiteral(Location span) =>
            new("INVALID_LITERAL", "Malformed ASCII character or string literal.", span);

        private Location Span(Location start) => start with { Length = _offset - start.Offset };
        private static bool IsLetter(char c) => char.IsAsciiLetter(c) || c == '_';

        private void Advance()
        {
            char consumed = source[_offset++];
            if (consumed is '\r' or '\n')
            {
                if (consumed == '\r' && !AtEnd && Current == '\n') _offset++;
                _line++;
                _column = 1;
            }
            else _column++;
        }
    }
}
