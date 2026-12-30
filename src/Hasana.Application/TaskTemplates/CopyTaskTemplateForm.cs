using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.TaskTemplates;

/// <summary>What copying a Task template to another project asks.</summary>
public sealed class CopyTaskTemplateForm
{
    public long TemplateId { get; set; }

    /// <summary>The id of the project that gets the copy.</summary>
    [Chosen(Refusal.MissingTemplateProject, Refusal.UnknownProject)]
    public long? ProjectId { get; set; }
}
