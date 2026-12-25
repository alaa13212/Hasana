using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.TaskTemplates;

internal sealed class TemplateReading(HasanaDbContext db, ITemplateOffers offers, IRichText richText) : ITemplateReading
{
    public async Task<IReadOnlyList<TemplateTaskView>> ReadAsync(TaskTemplate template, bool canChange, CancellationToken cancellationToken)
    {
        List<TaskTemplateTask> tasks = await db.TaskTemplateTasks.AsNoTracking().WithParts()
            .Where(task => task.TaskTemplateId == template.Id).OrderBy(task => task.Position).ToListAsync(cancellationToken);
        TemplateOffer offer = await offers.ReadAsync(TemplatePartIds.Of(tasks), template.ProjectTemplate, cancellationToken);
        IReadOnlyList<ShownText> descriptions = await richText.ShowAllAsync(tasks.Select(task => task.Description).ToList(), canChange, cancellationToken);
        List<TemplateAssignee> people = tasks.Where(task => task.AssigneeKind == TemplateAssigneeKind.Person).Select(TemplateAssignee.From).ToList();
        HashSet<TemplateAssignee> gone = people.Except(await offers.ReadAssignableAsync(people, cancellationToken)).ToHashSet();
        return tasks.Zip(descriptions, (task, shown) => TemplateTaskView.From(task, new TemplateTaskReadout(
            shown.Markdown,
            shown.Html,
            gone.Contains(TemplateAssignee.From(task)),
            FieldsOf(task, new FieldOwner(offer, template.HomeId)),
            TagsOf(task, offer),
            ProjectsOf(task, offer)))).ToList();
    }

    private static IReadOnlyList<TaskFieldView> FieldsOf(TaskTemplateTask task, FieldOwner owner) => task.FieldValues()
        .Where(value => owner.Offer.IsFieldReadable(value.CustomFieldId))
        .Select(value => (Field: owner.Offer.Fields[value.CustomFieldId], Value: value))
        .OrderBy(entry => entry.Field.ProjectId != owner.ProjectId).ThenBy(entry => entry.Field.ProjectId).ThenBy(entry => entry.Field.Position).ThenBy(entry => entry.Field.Id)
        .Select(entry => TaskFieldView.From(entry.Field, new TaskFieldReadout(entry.Value, entry.Field.ProjectId, owner.NameOf(entry.Field))))
        .ToList();

    private static IReadOnlyList<TagSummary> TagsOf(TaskTemplateTask task, TemplateOffer offer) => task.Tags
        .Where(tag => offer.IsTagReadable(tag.TagId))
        .Select(tag => TagSummary.From(tag.Tag))
        .OrderBy(tag => tag.Name, StringComparer.OrdinalIgnoreCase).ToList();

    private static IReadOnlyList<TemplateProject> ProjectsOf(TaskTemplateTask task, TemplateOffer offer) => task.Projects
        .Where(listing => offer.IsReadable(listing.ProjectId))
        .Select(listing => TemplateProject.From(listing.Project))
        .OrderBy(project => project.Name, StringComparer.OrdinalIgnoreCase).ThenBy(project => project.Id).ToList();

    /// <summary>What the caller may read of the fields, and the id of the template's own project.</summary>
    private readonly record struct FieldOwner(TemplateOffer Offer, long ProjectId)
    {
        /// <summary>The name of the project <paramref name="field" /> is from; null when it is the template's own.</summary>
        public string? NameOf(CustomField field) => field.ProjectId == ProjectId ? null : Offer.ReadableProjects[field.ProjectId].Name;
    }
}
