using System.Text.Json.Serialization;
using Hasana.Application.Reviews;

namespace Hasana.Application.TaskTemplates;

/// <summary>What a task of a Task template says of one Expected deliverable.</summary>
public sealed class TemplateExpectedForm : ExpectedDeliverableFormBase
{
    /// <summary>The id of the Expected deliverable in the template; null for a new one.</summary>
    public long? Id { get; set; }

    /// <summary>Whether it had a name or a kind when the person read it, which is not sent.</summary>
    [JsonIgnore]
    public bool HasSavedName { get; set; }

    /// <summary>Whether it is new, or had a name or a kind, and has no kind now.</summary>
    public override bool IsNameNeeded => HasNoKind && (Id is null || HasSavedName);

    /// <summary>The answers that keep <paramref name="expected" /> as it is.</summary>
    public static TemplateExpectedForm From(ExpectedDeliverableView expected)
    {
        TemplateExpectedForm form = new() { Id = expected.Id == 0 ? null : expected.Id, HasSavedName = expected is not { Name.Length: 0, Kind: null } };
        form.Fill(expected.Values);
        return form;
    }
}
