using Hasana.Application.Refusals;

namespace Hasana.Application.Forms;

/// <summary>An assignment refused without a Form, by a team that requires one.</summary>
public sealed class FormRequiredException(IReadOnlyList<OfferedForm> forms) : RefusedException(Refusal.FormRequired)
{
    /// <summary>The team's Offered forms that take answers, by name.</summary>
    public IReadOnlyList<OfferedForm> Forms { get; } = forms;
}
