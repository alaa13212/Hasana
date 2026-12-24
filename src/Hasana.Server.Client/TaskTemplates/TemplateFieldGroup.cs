using Hasana.Application.Tasks;

namespace Hasana.Server.Client.TaskTemplates;

/// <summary>The custom fields that a task of a Task template can be given a value for and that come from one project.</summary>
public sealed record TemplateFieldGroup(long ProjectId, IReadOnlyList<IFieldSummary> Fields);
