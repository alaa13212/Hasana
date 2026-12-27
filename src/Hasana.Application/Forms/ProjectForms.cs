namespace Hasana.Application.Forms;

/// <summary>The Forms of a project the reader is shown, in the order they were made, and whether the reader makes, changes, opens and closes them.</summary>
public sealed record ProjectForms(FormProject Project, bool CanChange, IReadOnlyList<FormSummary> Forms)
{
    /// <summary>These with <paramref name="forms" /> as the Forms.</summary>
    public ProjectForms Holding(IReadOnlyList<FormSummary> forms) => this with { Forms = forms };
}
