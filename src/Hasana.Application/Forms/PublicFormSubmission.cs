namespace Hasana.Application.Forms;

/// <summary>The answers sent through a Public form, with who sent them as they typed it.</summary>
public sealed class PublicFormSubmission
{
    public FormSubmission Answers { get; set; } = new();

    /// <summary>The name and email typed; null for none.</summary>
    public SentContact? Contact { get; set; }

    /// <summary>What was typed in the question people do not see; null or empty when nobody filled it in.</summary>
    public string? HiddenAnswer { get; set; }

    /// <summary>The answer to a sum set for this sending; null when it was not worked out.</summary>
    public SumAnswer? Sum { get; set; }
}
