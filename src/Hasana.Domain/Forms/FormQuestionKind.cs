namespace Hasana.Domain.Forms;

/// <summary>What answers a question of a <see cref="Form" /> takes.</summary>
public enum FormQuestionKind
{
    /// <summary>One line of plain text.</summary>
    ShortText,

    /// <summary>Rich text.</summary>
    LongText,

    /// <summary>A number.</summary>
    Number,

    /// <summary>A date.</summary>
    Date,

    /// <summary>A heading with text, which asks nothing.</summary>
    Heading,
}
