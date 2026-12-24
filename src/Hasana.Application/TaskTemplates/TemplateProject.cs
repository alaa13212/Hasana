using Hasana.Domain;

namespace Hasana.Application.TaskTemplates;

/// <summary>A project besides the template's own that lists a task of a Task template.</summary>
public sealed record TemplateProject(long Id, string Name) : INamed;
