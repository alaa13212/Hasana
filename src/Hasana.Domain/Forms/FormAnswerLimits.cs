using Hasana.Domain.Extensions;

namespace Hasana.Domain.Forms;

/// <summary>What a question holds its answers to besides their kind: the smallest and largest number, whole numbers only, and the most characters; each null or false for no limit.</summary>
public readonly record struct FormAnswerLimits(decimal? MinNumber, decimal? MaxNumber, bool IsWholeNumber, int? MaxCharacters)
{
    /// <summary>Whether some number is within the limits.</summary>
    public bool HasRoomForNumbers =>
        MinNumber is not { } min || MaxNumber is not { } max || (IsWholeNumber ? decimal.Ceiling(min) <= decimal.Floor(max) : min <= max);

    /// <summary>Whether a question of <paramref name="kind" /> may have the limits set, and they leave room for an answer.</summary>
    public bool Fit(FormQuestionKind kind)
    {
        bool isOnNumbers = MinNumber is not null || MaxNumber is not null || IsWholeNumber;
        return (!isOnNumbers || (kind == FormQuestionKind.Number && HasRoomForNumbers))
               && (MaxCharacters is not { } most || (most >= 1 && most <= kind.TextRoom()));
    }

    /// <summary>Whether <paramref name="number" /> is neither under the smallest nor over the largest.</summary>
    public bool Hold(decimal number) => !(number < MinNumber) && !(number > MaxNumber);
}
