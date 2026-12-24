using Hasana.Application.Refusals;

namespace Hasana.Application.TaskTemplates;

/// <summary>A Task template refused for assignees its tasks cannot go to, at least one.</summary>
public sealed class TemplateAssigneesRefusedException(TemplateAssigneesRefusal refusal) : RefusedException(refusal.Reason)
{
    public TemplateAssigneesRefusal Refusal { get; } = refusal;
}
