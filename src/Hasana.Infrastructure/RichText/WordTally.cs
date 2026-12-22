using System.Text;
using Hasana.Domain.Localisation;

namespace Hasana.Infrastructure.RichText;

/// <summary>How many words a text has and how many of them are right to left.</summary>
internal readonly record struct WordTally(int RightToLeft, int Total)
{
    /// <summary>The share of right-to-left words, in percent, from which a text is right to left.</summary>
    private const int RIGHT_TO_LEFT_PERCENT = 40;

    /// <summary>The blocks of Unicode that hold the letters of right-to-left scripts.</summary>
    private static readonly (int First, int Last)[] RIGHT_TO_LEFT_BLOCKS =
    [
        (0x0590, 0x08FF),
        (0xFB1D, 0xFDFF),
        (0xFE70, 0xFEFF),
        (0x10800, 0x10FFF),
        (0x1E800, 0x1EFFF),
    ];

    /// <summary>The direction the words give the text; null when it has none.</summary>
    public TextDirection? Direction
    {
        get
        {
            if (Total == 0)
                return null;

            return RightToLeft * 100 >= Total * RIGHT_TO_LEFT_PERCENT ? TextDirection.Rtl : TextDirection.Ltr;
        }
    }

    /// <summary>The tally of <paramref name="text" />, whose words are its parts between spaces that hold a letter, each in the direction of its first letter.</summary>
    public static WordTally Of(string text)
    {
        int rightToLeft = 0;
        int total = 0;
        bool isInWord = false;
        foreach (Rune rune in text.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune))
            {
                isInWord = false;
                continue;
            }

            if (isInWord || !Rune.IsLetter(rune))
                continue;

            isInWord = true;
            total++;
            if (IsRightToLeft(rune))
                rightToLeft++;
        }

        return new WordTally(rightToLeft, total);
    }

    private static bool IsRightToLeft(Rune letter) => Array.Exists(RIGHT_TO_LEFT_BLOCKS, block => letter.Value >= block.First && letter.Value <= block.Last);
}
