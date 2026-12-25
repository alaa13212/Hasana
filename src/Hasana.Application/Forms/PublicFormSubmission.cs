namespace Hasana.Application.Forms;

/// <summary>The answers sent through a Public form, with who sent them as they typed it.</summary>
public sealed class PublicFormSubmission
{
    public FormSubmission Answers { get; set; } = new();

    /// <summary>The name and email typed; null for none.</summary>
    public SentContact? Contact { get; set; }
}
