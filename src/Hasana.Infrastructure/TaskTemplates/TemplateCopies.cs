using Hasana.Application.SignIn;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Attachments;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.TaskTemplates;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.TaskTemplates;

internal sealed class TemplateCopies(HasanaDbContext db, IWorkChanges changes, ITemplateOffers offers, IMarkdownText markdownText, ICurrentSession session, TimeProvider clock) : ITemplateCopies
{
    public async Task<SavedTaskTemplate> CopyAsync(TaskTemplate template, Project project, CancellationToken cancellationToken) => (await CopyAsync([template], project, cancellationToken))[0];

    public async Task<IReadOnlyList<SavedTaskTemplate>> CopyAsync(IReadOnlyList<TaskTemplate> templates, Project project, CancellationToken cancellationToken)
    {
        if (templates.Count == 0)
            return [];

        List<CustomField> listed = await db.CustomFields.AsNoTracking().WithOptions<CustomField, CustomFieldOption>()
            .Where(field => field.ProjectId == project.Id && !field.IsOffList).ToListAsync(cancellationToken);
        return await CopyAsync(templates, new Destination(() => new TaskTemplate { ProjectId = project.Id }, project.Kind, listed) { TeamId = project.TeamId, Setup = templates[0].ProjectTemplate }, cancellationToken);
    }

    public async Task<IReadOnlyList<SavedTaskTemplate>> CopyAsync(IReadOnlyList<TaskTemplate> templates, ProjectTemplate target, CancellationToken cancellationToken) =>
        templates.Count == 0 ? [] : await CopyAsync(templates, new Destination(() => new TaskTemplate { ProjectTemplateId = target.Id }, target.Kind, target.OwnFields()) { TeamId = target.TeamId, Setup = target }, cancellationToken);

    private async Task<IReadOnlyList<SavedTaskTemplate>> CopyAsync(IReadOnlyList<TaskTemplate> templates, Destination destination, CancellationToken cancellationToken)
    {
        List<TaskTemplateTask> tasks = templates.SelectMany(template => template.Tasks).ToList();
        TemplateOffer offer = await offers.ReadAsync(TemplatePartIds.Of(tasks), destination.Setup, cancellationToken);
        CopyRoom room = new(destination, offer, await db.ReadCountingKindIdsAsync(tasks.SelectMany(task => task.Expected).Select(expected => expected.KindId), destination.TeamId, cancellationToken));
        List<MadeCopy> copies = templates.Select(template => Copy(template, room)).ToList();
        await changes.SaveSoFarAsync(cancellationToken);
        foreach ((TaskTemplate original, MadeCopy copy) in templates.Zip(copies))
        {
            foreach (Attachment picture in copy.Files.CopyPictures(original, original.Tasks, cancellationToken))
            {
                TextOwner.TaskTemplate(copy.Made.Id).Take(picture);
                db.Attachments.Add(picture);
            }
        }

        await changes.SaveSoFarAsync(cancellationToken);
        foreach (MadeCopy copy in copies)
        {
            foreach ((TaskTemplateTask original, TaskTemplateTask made) in copy.Tasks)
                made.Describe(copy.Files.Describe(original, markdownText, cancellationToken));
        }

        return copies.Select(copy => new SavedTaskTemplate(copy.Made.Id, copy.LeftOut.ToLeftOut())).ToList();
    }

    /// <summary>Adds a copy of <paramref name="template" />, its descriptions and their pictures still to come.</summary>
    private MadeCopy Copy(TaskTemplate template, CopyRoom room)
    {
        (Destination destination, TemplateOffer offer, IReadOnlyDictionary<long, long> countingIds) = room;
        TaskTemplate made = destination.NewTemplate();
        List<TaskTemplateTask> originals = template.Tasks.OrderBy(task => task.Position).ToList();
        LeftOutParts leftOut = new(offer);
        FieldMatch fields = new(template.HomeId, offer, destination.Listed);
        FileCopies files = new(leftOut, session.RequirePersonId(), clock.GetUtcNow());
        (made.Name, made.CreatedAt, made.CreatedById) = (template.Name, clock.GetUtcNow(), session.RequirePersonId());
        db.TaskTemplates.Add(made);
        Dictionary<long, TaskTemplateTask> copies = new();
        foreach ((TaskTemplateTask original, (IReadOnlySet<long> projectIds, IReadOnlySet<long> skippedIds)) in originals.Zip(originals.HomesAlong(made.HomeId, offer.ReadableProjects.Keys.ToHashSet())))
        {
            TaskTemplateTask copy = copies[original.Id] = CopyOf(original, countingIds);
            made.Tasks.Add(copy);
            copy.IsMilestone = original.IsMilestone && destination.Kind == ProjectKind.Delivery;
            if (original.IsMilestone && !copy.IsMilestone)
                leftOut.AddMilestone(original);

            foreach (TemplateTaskProject listing in original.Projects.Where(listing => listing.ProjectId != made.HomeId))
            {
                if (offer.IsReadable(listing.ProjectId))
                    copy.Projects.Add(new TemplateTaskProject { ProjectId = listing.ProjectId });
                else
                    leftOut.Add(listing);
            }

            foreach (TemplateTaskField value in original.FieldValues())
            {
                if (fields.Find(value, projectIds) is not { } matched)
                    leftOut.Add(value, skippedIds);
                else if (copy.FieldIds().All(fieldId => fieldId != matched.CustomFieldId))
                    copy.Give(fields.FieldOf(matched), FieldAnswer.From(matched));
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

        return new MadeCopy(made, originals.Select(original => (original, copies[original.Id])).ToList(), files, leftOut);
    }

    /// <summary>A copy of what <paramref name="original" /> holds itself, whatever project it is in, with the kinds that <paramref name="countingIds" /> give in place of those it expects.</summary>
    private static TaskTemplateTask CopyOf(TaskTemplateTask original, IReadOnlyDictionary<long, long> countingIds) => new()
    {
        Position = original.Position,
        Depth = original.Depth,
        Name = original.Name,
        StartAfter = original.StartAfter,
        DueAfter = original.DueAfter,
        AssigneeKind = original.AssigneeKind,
        AssigneeId = original.AssigneeId,
        AssigneeTeamId = original.AssigneeTeamId,
        DeletedTeamId = original.DeletedTeamId,
        Repeat = TemplateRepeat.Of(original.Repeat?.Pattern),
        Followers = original.Followers.Select(follower => new TemplateTaskFollower { PersonId = follower.PersonId }).ToList(),
        Expected = original.Expected.OrderBy(expected => expected.Id).Select(expected => new TemplateExpectedDeliverable { Values = expected.Values.Renewed(countingIds) }).ToList(),
    };

    /// <summary>Where copies go, what the caller may use of what they name, and the kinds that count there, by the ids of those they expect.</summary>
    private readonly record struct CopyRoom(Destination Destination, TemplateOffer Offer, IReadOnlyDictionary<long, long> CountingIds);

    /// <summary>Where copies go: a new template that knows what it belongs to, the kind of the project it makes tasks in, and the fields that project lists.</summary>
    private readonly record struct Destination(Func<TaskTemplate> NewTemplate, ProjectKind Kind, IReadOnlyList<CustomField> Listed)
    {
        /// <summary>The id of the team whose project or project template the copies belong to.</summary>
        public required long TeamId { get; init; }

        /// <summary>The project template the copies or the originals belong to, with its setup; null for neither.</summary>
        public required ProjectTemplate? Setup { get; init; }
    }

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

        /// <summary>The field <paramref name="matched" />, which <see cref="Find" /> answered, is a value of.</summary>
        public CustomField FieldOf(TemplateTaskField matched) => Listed.FirstOrDefault(field => field.Id == matched.CustomFieldId) ?? Offer.Fields[matched.CustomFieldId];

        private static bool IsSameName(string name, string other) => string.Equals(name, other, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A copy that was added, each of its tasks beside the one it copies, with its files and what it lost.</summary>
    private readonly record struct MadeCopy(TaskTemplate Made, IReadOnlyList<(TaskTemplateTask Original, TaskTemplateTask Copy)> Tasks, FileCopies Files, LeftOutParts LeftOut);
}
