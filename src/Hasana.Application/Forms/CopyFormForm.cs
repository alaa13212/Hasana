using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Forms;

/// <summary>What copying a Form asks: the Form, the project the copy goes in, which may be its own, and the name of the copy.</summary>
public sealed class CopyFormForm
{
    public long FormId { get; set; }

    public long ProjectId { get; set; }

    [ValidDisplayName(Refusal.MissingFormName)]
    public string Name { get; set; } = string.Empty;
}
