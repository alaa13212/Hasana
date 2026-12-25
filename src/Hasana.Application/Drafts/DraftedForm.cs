using Hasana.Domain.Forms;

namespace Hasana.Application.Drafts;

/// <summary>The Form one of the caller's drafts answers: what its link names it by, and whether it can be sent now.</summary>
public sealed record DraftedForm(long Id, Guid Key, string Name, bool IsOpen)
{
    /// <summary>The Form <paramref name="form" />, read with its project.</summary>
    public static DraftedForm From(Form form) => new(form.Id, form.LinkKey, form.Name, form.IsTakingAnswers);
}
