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

    /// <summary>One of the question's options.</summary>
    SingleChoice,

    /// <summary>Any of the question's options.</summary>
    MultipleChoice,

    /// <summary>Yes or no.</summary>
    YesNo,

    /// <summary>A date.</summary>
    Date,

    /// <summary>A length of time in hours and minutes.</summary>
    Duration,

    /// <summary>Files and links.</summary>
    Files,

    /// <summary>A heading with text, which asks nothing.</summary>
    Heading,
}
