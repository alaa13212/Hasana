namespace Hasana.Application.Forms;

/// <summary>What opening or closing a Form asks.</summary>
public sealed class FormOpenForm
{
    public long FormId { get; set; }

    public bool IsOpen { get; set; }
}
