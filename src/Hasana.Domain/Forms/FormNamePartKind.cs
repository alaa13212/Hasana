namespace Hasana.Domain.Forms;

/// <summary>What a part of the name a <see cref="Form" /> gives its tasks is.</summary>
public enum FormNamePartKind
{
    /// <summary>The answer to a question.</summary>
    Answer,

    /// <summary>The name of whoever sends the Form.</summary>
    Sender,

    /// <summary>The name of the Form.</summary>
    FormName,
}
