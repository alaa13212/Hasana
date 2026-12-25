namespace Hasana.Application.Forms;

/// <summary>The answers sent through a Form.</summary>
public sealed class FormSubmission
{
    /// <summary>The key of the link the Form was opened by.</summary>
    public Guid Key { get; set; }

    /// <summary>The version of the Form the answers were given to.</summary>
    public int Version { get; set; }

    /// <summary>The answers given; a question left unanswered has none.</summary>
    public List<SubmittedAnswer> Answers { get; set; } = new();
}
