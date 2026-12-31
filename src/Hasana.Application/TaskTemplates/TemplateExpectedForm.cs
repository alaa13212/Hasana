using Hasana.Application.Reviews;

namespace Hasana.Application.TaskTemplates;

/// <summary>What a task of a Task template says of one Expected deliverable.</summary>
public sealed class TemplateExpectedForm : ExpectedDeliverableFormBase
{
    /// <summary>The id of the Expected deliverable in the template; null for a new one.</summary>
    public long? Id { get; set; }

    /// <summary>Whether the template holds it with neither a name nor a kind, as one whose kind is gone.</summary>
    public bool IsNameless { get; set; }

    public override bool IsNameNeeded => HasNoKind && !IsNameless;

    /// <summary>The answers that keep <paramref name="expected" /> as it is.</summary>
    public static TemplateExpectedForm From(ExpectedDeliverableView expected)
    {
        TemplateExpectedForm form = new() { Id = expected.Id == 0 ? null : expected.Id, IsNameless = expected is { Id: > 0, Name.Length: 0, Kind: null } };
        form.Fill(expected.Values);
        return form;
    }
}
