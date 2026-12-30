using Hasana.Domain.Comments;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Infrastructure.RichText;

/// <summary>The description of <paramref name="Item" />, a project template or a task of a Task template, that said <paramref name="Before" /> until now.</summary>
internal readonly record struct TemplateDescriptionEdit(IDescribed Item, string Before)
{
    public long? ProjectTemplateId => (Item as ProjectTemplate)?.Id;

    public long? TemplateTaskId => (Item as TaskTemplateTask)?.Id;
}
