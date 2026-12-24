namespace Hasana.Application.Forms;

/// <summary>What questions lost when options they depended on went: those that still depend on others, and those that now always show.</summary>
public sealed record LostConditions(IReadOnlyList<FormQuestionForm> Narrowed, IReadOnlyList<FormQuestionForm> AlwaysShown)
{
    public static readonly LostConditions NONE = new([], []);
}
