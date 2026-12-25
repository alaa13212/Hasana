namespace Hasana.Domain.Forms;

/// <summary>How much of a Form people see at once as they fill it in; stored as its number.</summary>
public enum FormPace
{
    /// <summary>All of its questions.</summary>
    OnePage,

    /// <summary>One question, and at the end every answer.</summary>
    OneQuestionAtATime,
}
