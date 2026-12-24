using Hasana.Application.SignIn;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Attachments;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.TaskTemplates;

internal sealed class TemplateCopies(HasanaDbContext db, IWorkChanges changes, ITemplateOffers offers, IMarkdownText markdownText, ICurrentSession session, TimeProvider clock) : ITemplateCopies
{
    public async Task<SavedTaskTemplate> CopyAsync(TaskTemplate template, Project project, CancellationToken cancellationToken)
    {
        List<TaskTemplateTask> originals = template.Tasks.OrderBy(task => task.Position).ToList();
        TemplateOffer offer = await offers.ReadAsync(TemplatePartIds.Of(originals), cancellationToken);
        LeftOutParts leftOut = new(offer);
        List<CustomField> listed = await db.CustomFields.AsNoTracking().WithOptions<CustomField, CustomFieldOption>()
            .Where(field => field.ProjectId == project.Id && !field.IsOffList).ToListAsync(cancellationToken);
        FieldMatch fields = new(template.ProjectId, offer, listed);
        FileCopies files = new(leftOut, session.RequirePersonId(), clock.GetUtcNow());
        TaskTemplate made = new() { ProjectId = project.Id, Name = template.Name, CreatedAt = clock.GetUtcNow(), CreatedById = session.RequirePersonId() };
        db.TaskTemplates.Add(made);
        Dictionary<long, TaskTemplateTask> copies = new();
        foreach ((TaskTemplateTask original, (IReadOnlySet<long> projectIds, IReadOnlySet<long> skippedIds)) in originals.Zip(originals.HomesAlong(project.Id, offer.ReadableProjects.Keys.ToHashSet())))
        {
            TaskTemplateTask copy = copies[original.Id] = CopyOf(original);
            made.Tasks.Add(copy);
            copy.IsMilestone = original.IsMilestone && project.Kind == ProjectKind.Delivery;
            if (original.IsMilestone && !copy.IsMilestone)
                leftOut.AddMilestone(original);

            foreach (TemplateTaskProject listing in original.Projects.Where(listing => listing.ProjectId != project.Id))
            {
                if (offer.IsReadable(listing.ProjectId))
                    copy.Projects.Add(new TemplateTaskProject { ProjectId = listing.ProjectId });
                else
                    leftOut.Add(listing);
            }

            foreach (TemplateTaskField value in original.Fields)
            {
                if (fields.Find(value, projectIds) is not { } matched)
                    leftOut.Add(value, skippedIds);
                else if (copy.Fields.All(field => field.CustomFieldId != matched.CustomFieldId))
                    copy.Fields.Add(matched);
            }

            foreach (TemplateTaskTag tag in original.Tags)
            {
                if (offer.IsTagListed(tag.TagId, projectIds))
                    copy.Tags.Add(new TemplateTaskTag { TagId = tag.TagId });
                else
                    leftOut.Add(tag, skippedIds);
            }

            foreach (Attachment file in files.Copy(original))
            {
                file.TaskTemplate = made;
                copy.Attachments.Add(file);
            }
        }

        foreach (TaskTemplateTask original in originals)
            copies[original.Id].BlockedBy.AddRange(original.BlockedBy.Select(link => new TemplateDependency { BlockingTask = copies[link.BlockingTaskId], Type = link.Type }));

        await changes.SaveSoFarAsync(cancellationToken);
        foreach (TaskTemplateTask original in originals)
            copies[original.Id].Describe(files.Describe(original, markdownText, cancellationToken));

        return new SavedTaskTemplate(made.Id, leftOut.ToLeftOut());
    }

    /// <summary>A copy of what <paramref name="original" /> holds itself, whatever project it is in.</summary>
    private static TaskTemplateTask CopyOf(TaskTemplateTask original) => new()
    {
        Position = original.Position,
        Depth = original.Depth,
        Name = original.Name,
        StartAfter = original.StartAfter,
        DueAfter = original.DueAfter,
        AssigneeKind = original.AssigneeKind,
        AssigneeId = original.AssigneeId,
        AssigneeTeamId = original.AssigneeTeamId,
        Repeat = TemplateRepeat.Of(original.Repeat?.Pattern),
        Followers = original.Followers.Select(follower => new TemplateTaskFollower { PersonId = follower.PersonId }).ToList(),
    };

    /// <summary>Finds what a value of a field of the project a template is copied from becomes, given the fields <paramref name="Listed" /> of the one it is copied to.</summary>
    private sealed record FieldMatch(long FromProjectId, TemplateOffer Offer, IReadOnlyList<CustomField> Listed)
    {
        /// <summary>
        ///     The same value when one of <paramref name="projectIds" /> lists its field, or that of the field with the same name and kind, and option, in the project copied to;
        ///     null for neither.
        /// </summary>
        public TemplateTaskField? Find(TemplateTaskField value, IReadOnlySet<long> projectIds)
        {
            if (Offer.IsFieldListed(value.CustomFieldId, projectIds))
                return TemplateTaskField.Of(value.CustomFieldId, value);

            CustomField field = Offer.Fields[value.CustomFieldId];
            if (field.ProjectId != FromProjectId || Listed.FirstOrDefault(other => other.Kind == field.Kind && IsSameName(other.Name, field.Name)) is not { } match)
                return null;

            if (value.OptionId is not { } optionId)
                return TemplateTaskField.Of(match.Id, value);

            string option = field.Options.Single(item => item.Id == optionId).Name;
            return match.Options.FirstOrDefault(other => IsSameName(other.Name, option)) is { } chosen ? new TemplateTaskField { CustomFieldId = match.Id, OptionId = chosen.Id } : null;
        }

        private static bool IsSameName(string name, string other) => string.Equals(name, other, StringComparison.OrdinalIgnoreCase);
    }
}
