using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>Words that hold the name of something hidden, <paramref name="Name" /> being that name.</summary>
internal readonly record struct HiddenName(string Words, string Name)
{
    /// <summary>What stands after words that were cut short: an ellipsis, or the end of a quote.</summary>
    private static readonly char[] CUT_MARKS = ['\u2026', '\u201D', '\u00BB'];

    /// <summary><paramref name="text" /> with <paramref name="general" /> in place of the words wherever they stand, whole or cut short within the name, in any case.</summary>
    public string ReplaceIn(string text, string general)
    {
        string replaced = text.ReplaceWords(Words, general);
        int mark = replaced.LastIndexOfAny(CUT_MARKS);
        while (mark > 0)
        {
            int start = StartOfCutWords(replaced[..mark]);
            if (start < mark)
                replaced = replaced[..start] + general + replaced[mark..];

            mark = start > 0 ? replaced.LastIndexOfAny(CUT_MARKS, start - 1) : 0;
        }

        return replaced;
    }

    /// <summary>Where in <paramref name="text" /> the words start that it ends with, cut short within the name; its length for nowhere.</summary>
    private int StartOfCutWords(string text)
    {
        int shortest = Words.IndexOf(Name, StringComparison.Ordinal) + 1;
        for (int length = Words.Length - 1; length >= shortest; length--)
        {
            string cut = Words[..length].TrimEnd();
            int start = text.Length - cut.Length;
            if (text.EndsWith(cut, StringComparison.OrdinalIgnoreCase) && (start == 0 || !char.IsLetterOrDigit(text[start - 1])))
                return start;
        }

        return text.Length;
    }
}
