using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Forms;

/// <summary>What making a Form asks: its project and its name.</summary>
public sealed class NewFormForm
{
    public long ProjectId { get; set; }

    [ValidDisplayName(Refusal.MissingFormName)]
    public string Name { get; set; } = string.Empty;
}
