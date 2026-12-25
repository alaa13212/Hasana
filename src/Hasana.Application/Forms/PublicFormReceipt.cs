namespace Hasana.Application.Forms;

/// <summary>What sending a Public form answers: the Form's text for afterwards alone, empty for none.</summary>
public sealed record PublicFormReceipt(string AfterSending)
{
    /// <summary>What is told of <paramref name="sent" />, without the task it made.</summary>
    public static PublicFormReceipt From(SentForm sent) => new(sent.AfterSending);
}
