using Hasana.Application.Comments;
using Hasana.Application.Intake;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Comments;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Comments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Tasks;
using Hasana.Infrastructure.MyWork;
using Hasana.Application.MyWork;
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
    IRuleExpectedItems expected,
    IIntakeService intake,
    ITaskAccess access,
    ITaskFollowing following,
    ICommentWriter comments,
    IMyTaskMoves moves) : IRuleEffects
{
    public async Task<RuleRunNote?> ApplyAsync(RuleDeed deed, CancellationToken cancellationToken)
    {
        (Rule rule, RuleEffect effect, long taskId) = deed;
        switch (effect)
        {
            case { Kind: RuleActionKind.MoveToSection, SectionId: { } sectionId }:
                await homes.MoveTaskAsync(new MoveTaskForm { TaskId = taskId, ProjectId = rule.ProjectId!.Value, SectionId = sectionId }, cancellationToken);
                break;
            case { Kind: RuleActionKind.SetStatus, Status: { } status }:
                await tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = status }, cancellationToken);
                break;
            case { Kind: RuleActionKind.Assign }:
                await waiting.ChangeNotingCausesAsync(taskId, () => tasks.AssignTaskAsync(new AssignTaskForm { TaskId = taskId, PersonId = effect.PersonId, TeamId = effect.TeamId ?? rule.TeamId }, cancellationToken), cancellationToken);
                break;
            case { Kind: RuleActionKind.Forward }:
                await intake.ForwardAsync(new SendToTeamForm { TaskId = taskId, TeamId = effect.TeamId }, cancellationToken);
                break;
            case { Kind: RuleActionKind.AskRequester, Comment: { } question }:
                await intake.AskRequesterAsync(new AskRequesterForm { TaskId = taskId, Question = question }, cancellationToken);
                break;
            case { Kind: RuleActionKind.AddComment, Comment: { } comment }:
                return await CommentAsync(effect with { Comment = comment }, taskId, cancellationToken);
            case { Kind: RuleActionKind.AddFollowers }:
                await FollowAsync(effect, taskId, cancellationToken);
                break;
            case { Kind: RuleActionKind.SetField or RuleActionKind.ClearField, FieldId: { } fieldId }:
                SetFieldValueForm form = new() { TaskId = taskId, FieldId = fieldId };
                form.Take(effect.Value ?? default);
                await fields.SetFieldValueAsync(form, cancellationToken);
                break;
            case { Kind: RuleActionKind.AddTag, TagId: { } tagId }:
                await tags.AddTagAsync(new AddTagForm { TaskId = taskId, TagId = tagId }, cancellationToken);
                break;
            case { Kind: RuleActionKind.RemoveTag, TagId: { } tagId }:
                await tags.RemoveTagAsync(new RemoveTagForm { TaskId = taskId, TagId = tagId }, cancellationToken);
                break;
            case { Kind: RuleActionKind.SetDate or RuleActionKind.ClearDate }:
                await dates.SetAsync(deed, cancellationToken);
                break;
            case { Kind: RuleActionKind.AddToProject }:
                await RequirePlaceAsync(deed, cancellationToken);
                await homes.AddHomeAsync(new AddHomeForm { TaskId = taskId, ProjectId = effect.ProjectId, SectionId = effect.SectionId }, cancellationToken);
                break;
            case { Kind: RuleActionKind.RemoveFromProject }:
                await homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = taskId, ProjectId = rule.ProjectId!.Value }, cancellationToken);
                break;
            case { Kind: RuleActionKind.AddSubtasks }:
                await maker.AddSubtasksAsync(deed, cancellationToken);
                break;
            case { Kind: RuleActionKind.AddExpected }:
                return await expected.AddAsync(deed, cancellationToken);
            case { Kind: RuleActionKind.CreateTask }:
                await RequirePlaceAsync(deed, cancellationToken);
                await maker.CreateAsync(deed, cancellationToken);
                break;
            case { Kind: RuleActionKind.MoveToMySection or RuleActionKind.MoveToRecent }:
                await MoveOnMyTasksAsync(deed, cancellationToken);
                break;
            default:
                throw new InvalidOperationException($"Rule {rule.Id} has an action of kind {effect.Kind} with nothing to do.");
        }

        return null;
    }

    /// <summary>Puts the task on top of the section <paramref name="deed" /> names on the My Tasks of the Rule's person, or of Recently assigned; refuses with <see cref="Refusal.UnknownTask" /> one that is not there.</summary>
    private async Task MoveOnMyTasksAsync(RuleDeed deed, CancellationToken cancellationToken)
    {
        MoveMyTaskForm place = new() { TaskId = deed.TaskId, SectionId = deed.Effect.SectionId, IsOnTop = true };
        if ((await moves.MoveTogetherAsync(new MyTasksMove([deed.TaskId], place) { ShouldKeepBack = true }, cancellationToken)).Count > 0)
            throw new RefusedException(Refusal.UnknownTask);
    }

    /// <summary>Refuses with <see cref="Refusal.UnknownProject" /> when the project <paramref name="deed" /> names is gone, and with <see cref="Refusal.RuleProjectOfOtherTeam" /> unless the team that looks after the Rule owns it.</summary>
    private async Task RequirePlaceAsync(RuleDeed deed, CancellationToken cancellationToken)
    {
        (long? ownId, long? namedId) = (deed.Rule.ProjectId, deed.Effect.ProjectId);
        Dictionary<long, long> teamIds = await db.Projects.Where(project => project.Id == ownId || project.Id == namedId).ToDictionaryAsync(project => project.Id, project => project.TeamId, cancellationToken);
        if (namedId is not { } otherId || !teamIds.TryGetValue(otherId, out long teamId))
            throw new RefusedException(Refusal.UnknownProject);

        if (teamId != (deed.Rule.TeamId ?? teamIds[ownId!.Value]))
            throw new RefusedException(Refusal.RuleProjectOfOtherTeam);
    }

    /// <summary>Adds the comment, below a line that mentions those of its roles who are there; notes when it has roles, none of them is there and its text mentions no person or team, and refuses with <see cref="Refusal.RuleNobodyToMention" /> when that text shows nothing either.</summary>
    private async Task<RuleRunNote?> CommentAsync(RuleEffect effect, long taskId, CancellationToken cancellationToken)
    {
        WrittenComment text = await comments.ReadAsync(new NewCommentForm { TaskId = taskId, Body = effect.Comment! }, cancellationToken);
        RuleRunNote? note = null;
        await changes.ChangeTasksAsync(text.TasksToHold, async () =>
        {
            note = null;
            long[] mentionedIds = await ReadActiveAsync(effect.Roles, await access.RequireReadAsync(taskId, cancellationToken), cancellationToken);
            WrittenComment written = text;
            if (mentionedIds.Length > 0)
            {
                string mentions = string.Join(' ', mentionedIds.Select(personId => new MentionLink(MentionKind.Person, personId).ToMarkdown()));
                written = await comments.ReadAsync(new NewCommentForm { TaskId = taskId, Body = $"{mentions}\n\n{effect.Comment}" }, cancellationToken);
            }
            else if (effect.Roles != RuleRoles.None && !text.Words.Mentions.Any(mention => mention.Kind is MentionKind.Person or MentionKind.Team))
                note = text.Words.IsSeen ? RuleRunNote.NobodyMentioned : throw new RefusedException(Refusal.RuleNobodyToMention);

            await comments.AddAsync(written, cancellationToken);
        }, cancellationToken);
        return note;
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
