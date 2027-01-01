namespace Hasana.Server.Apis.Tests;

/// <summary>A place in the text of SQL statements.</summary>
internal readonly record struct SqlPlace(string Text, int At)
{
    /// <summary>Whether <paramref name="word" /> stands here.</summary>
    public bool Is(string word) => string.CompareOrdinal(Text, At, word, 0, word.Length) == 0;

    /// <summary>The place <paramref name="length" /> characters on.</summary>
    public SqlPlace Past(int length) => this with { At = At + length };

    /// <summary>The next place without white space.</summary>
    public SqlPlace PastSpace()
    {
        int at = At;
        while (at < Text.Length && char.IsWhiteSpace(Text[at]))
            at++;

        return this with { At = at };
    }

    /// <summary>Where the clause that goes on here ends: at the first of <paramref name="ends" /> outside its parentheses, or with its query.</summary>
    public int ClauseEnd(params string[] ends)
    {
        int depth = 0;
        for (int index = At; index < Text.Length; index++)
        {
            char current = Text[index];
            if (current is '\'' or '"')
            {
                index = Text.IndexOf(current, index + 1);
                if (index < 0)
                    return Text.Length;
            }
            else if (current == '-' && (this with { At = index }).Is("--"))
            {
                index = Text.IndexOf('\n', index);
                if (index < 0)
                    return Text.Length;
            }
            else if (current == '(')
                depth++;
            else if (current == ')' && depth-- == 0)
                return index;
            else if (depth == 0 && (current == ';' || IsWordStart(index) && Array.Exists(ends, new SqlPlace(Text, index).Is)))
                return index;
        }

        return Text.Length;
    }

    private bool IsWordStart(int index) => char.IsAsciiLetterUpper(Text[index]) && (index == At || char.IsWhiteSpace(Text[index - 1]));
}
