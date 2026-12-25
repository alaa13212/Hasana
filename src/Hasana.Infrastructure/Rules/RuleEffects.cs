using Hasana.Application.Comments;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Comments;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Comments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleEffects(
    HasanaDbContext db,
    IWorkChanges changes,
    IChangeActor actor,
    ITaskService tasks,
    ITaskHomeService homes,
    ICustomFieldService fields,
    ITagService tags,
    IRuleDateSetter dates,
    IRuleDates waiting,
    IRuleTaskMaker maker,
    ITaskAccess access,
    ITaskFollowing following,
    ICommentWriter comments) : IRuleEffects
{
    public async Task ApplyAsync(RuleDeed deed, CancellationToken cancellationToken)
    {
        (Rule rule, RuleEffect effect, long taskId) = deed;
        switch (effect)
        {
            case { Kind: RuleActionKind.MoveToSection, SectionId: { } sectionId }:
                await homes.MoveTaskAsync(new MoveTaskForm { TaskId = taskId, ProjectId = rule.ProjectId, SectionId = sectionId }, cancellationToken);
                break;
            case { Kind: RuleActionKind.MoveToSection }:
                throw new RefusedException(Refusal.UnknownSection);
            case { Kind: RuleActionKind.SetStatus, Status: { } status }:
                await tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = status }, cancellationToken);
                break;
            case { Kind: RuleActionKind.Assign }:
                await waiting.ChangeNotingCausesAsync(taskId, () => tasks.AssignTaskAsync(new AssignTaskForm { TaskId = taskId, PersonId = effect.PersonId, TeamId = effect.TeamId }, cancellationToken), cancellationToken);
                break;
            case { Kind: RuleActionKind.AddComment, Comment: { } comment }:
                await CommentAsync(effect with { Comment = comment }, taskId, cancellationToken);
                break;
            case { Kind: RuleActionKind.AddFollowers }:
                await FollowAsync(effect, taskId, cancellationToken);
                break;
            case { Kind: RuleActionKind.SetField or RuleActionKind.ClearField }:
                await AnswerFieldAsync(effect, taskId, cancellationToken);
                break;
            case { Kind: RuleActionKind.AddTag }:
                await tags.AddTagAsync(new AddTagForm { TaskId = taskId, TagId = effect.TagId ?? throw new RefusedException(Refusal.UnknownTag) }, cancellationToken);
                break;
            case { Kind: RuleActionKind.RemoveTag }:
                await tags.RemoveTagAsync(new RemoveTagForm { TaskId = taskId, TagId = effect.TagId ?? throw new RefusedException(Refusal.UnknownTag) }, cancellationToken);
                break;
            case { Kind: RuleActionKind.SetDate or RuleActionKind.ClearDate }:
                await dates.SetAsync(deed, cancellationToken);
                break;
            case { Kind: RuleActionKind.AddToProject }:
                await RequirePlaceAsync(deed, cancellationToken);
                await homes.AddHomeAsync(new AddHomeForm { TaskId = taskId, ProjectId = effect.ProjectId, SectionId = effect.SectionId }, cancellationToken);
                break;
            case { Kind: RuleActionKind.RemoveFromProject }:
                await homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = taskId, ProjectId = rule.ProjectId }, cancellationToken);
                break;
            case { Kind: RuleActionKind.AddSubtasks }:
                await maker.AddSubtasksAsync(deed, cancellationToken);
                break;
            case { Kind: RuleActionKind.CreateTask }:
                await RequirePlaceAsync(deed, cancellationToken);
                await maker.CreateAsync(deed, cancellationToken);
                break;
            default:
                throw new InvalidOperationException($"Rule {rule.Id} has an action of kind {effect.Kind} with nothing to do.");
        }
    }

    /// <summary>Sets the Custom field to what <paramref name="effect" /> says, or clears it; refuses a field or an option that was removed.</summary>
    private async Task AnswerFieldAsync(RuleEffect effect, long taskId, CancellationToken cancellationToken)
    {
        if (effect is { Kind: RuleActionKind.SetField, Value: null })
            throw new RefusedException(Refusal.UnknownOption);

        await fields.SetFieldValueAsync(new SetFieldValueForm
        {
            TaskId = taskId,
            FieldId = effect.FieldId ?? throw new RefusedException(Refusal.UnknownField),
            Text = effect.Value?.Text ?? string.Empty,
            Number = effect.Value?.Number,
            OptionId = effect.Value?.OptionId,
        }, cancellationToken);
    }

    /// <summary>Refuses with <see cref="Refusal.UnknownProject" /> when the project <paramref name="deed" /> names is gone, with <see cref="Refusal.RuleProjectOfOtherTeam" /> unless the team of the Rule's project owns it, and with <see cref="Refusal.UnknownSection" /> when the section named there is gone.</summary>
    private async Task RequirePlaceAsync(RuleDeed deed, CancellationToken cancellationToken)
    {
        (long ownId, long? namedId) = (deed.Rule.ProjectId, deed.Effect.ProjectId);
        Dictionary<long, long> teamIds = await db.Projects.Where(project => project.Id == ownId || project.Id == namedId).ToDictionaryAsync(project => project.Id, project => project.TeamId, cancellationToken);
        if (namedId is not { } otherId || !teamIds.TryGetValue(otherId, out long teamId))
            throw new RefusedException(Refusal.UnknownProject);

        if (teamId != teamIds[ownId])
            throw new RefusedException(Refusal.RuleProjectOfOtherTeam);

        if (deed.Effect.IsSectionGone)
            throw new RefusedException(Refusal.UnknownSection);
    }

    /// <summary>Adds the comment, below a line that mentions those of its roles who are there; refuses when it has roles, none of them is there and its text mentions no person or team.</summary>
    private async Task CommentAsync(RuleEffect effect, long taskId, CancellationToken cancellationToken)
    {
        WrittenComment text = await comments.ReadAsync(new NewCommentForm { TaskId = taskId, Body = effect.Comment! }, cancellationToken);
        await changes.ChangeTasksAsync(text.TasksToHold, async () =>
        {
            long[] mentionedIds = await ReadActiveAsync(effect.Roles, await access.RequireReadAsync(taskId, cancellationToken), cancellationToken);
            WrittenComment written = text;
            if (mentionedIds.Length > 0)
            {
                string mentions = string.Join(' ', mentionedIds.Select(personId => $"[]({new MentionLink(MentionKind.Person, personId).ToAddress()})"));
                written = await comments.ReadAsync(new NewCommentForm { TaskId = taskId, Body = $"{mentions}\n\n{effect.Comment}" }, cancellationToken);
            }
            else if (effect.Roles != RuleRoles.None && !text.Mentions.Any(mention => mention.Kind is MentionKind.Person or MentionKind.Team))
            {
                throw new RefusedException(Refusal.RuleNobodyToMention);
            }

            await comments.AddAsync(written, cancellationToken);
        }, cancellationToken);
    }

    private Task FollowAsync(RuleEffect effect, long taskId, CancellationToken cancellationToken) =>
        changes.ChangeTaskAsReaderAsync(taskId, async task =>
        {
            long[] personIds = [.. effect.People?.Ids ?? [], .. await ReadActiveAsync(effect.Roles, task, cancellationToken)];
            if (!await following.AddAsync([taskId], personIds, cancellationToken))
                throw new RefusedException(Refusal.RuleNobodyToFollow);
        }, cancellationToken);

    /// <summary>The ids of the active people who are <paramref name="roles" /> to <paramref name="task" />, each once, in the order of the roles.</summary>
    private async Task<long[]> ReadActiveAsync(RuleRoles roles, TaskItem task, CancellationToken cancellationToken)
    {
        (RuleRoles Role, long? PersonId)[] held = [(RuleRoles.Assignee, task.AssigneeId), (RuleRoles.Requester, task.RequesterId), (RuleRoles.SetOffBy, actor.Rule?.Cause.SetOffBy.PersonId)];
        long[] personIds = held.Where(part => roles.HasFlag(part.Role)).Select(part => part.PersonId).OfType<long>().Distinct().ToArray();
        long[] activeIds = await db.People.Where(person => personIds.Contains(person.Id) && person.DeactivatedAt == null).Select(person => person.Id).ToArrayAsync(cancellationToken);
        return personIds.Where(activeIds.Contains).ToArray();
    }
}
