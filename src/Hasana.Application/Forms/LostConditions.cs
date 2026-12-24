namespace Hasana.Application.Forms;

/// <summary>What questions lost when options they depended on went: those that still depend on others, and those that now always show.</summary>
public sealed record LostConditions(IReadOnlyList<FormQuestionForm> Narrowed, IReadOnlyList<FormQuestionForm> AlwaysShown)
{
    public static readonly LostConditions NONE = new([], []);

    /// <summary>These and what <paramref name="later" /> lost after them, each question once, as it was left last.</summary>
    public LostConditions Then(LostConditions later)
    {
        List<FormQuestionForm> alwaysShown = AlwaysShown.Union(later.AlwaysShown).ToList();
        return new LostConditions(Narrowed.Union(later.Narrowed).Except(alwaysShown).ToList(), alwaysShown);
    }
}
