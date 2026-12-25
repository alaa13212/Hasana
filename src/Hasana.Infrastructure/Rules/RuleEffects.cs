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
                await tasks.AssignTaskAsync(new AssignTaskForm { TaskId = taskId, PersonId = effect.PersonId, TeamId = effect.TeamId }, cancellationToken);
                break;
            case { Kind: RuleActionKind.AddComment, Comment: { } comment }:
                await CommentAsync(effect with { Comment = comment }, taskId, cancellationToken);
                break;
            case { Kind: RuleActionKind.AddFollowers }:
                await FollowAsync(effect, taskId, cancellationToken);
                break;
            default:
                throw new InvalidOperationException($"Rule {rule.Id} has an action of kind {effect.Kind} with nothing to do.");
        }
    }

    /// <summary>Adds the comment, below a line that mentions those of its roles who are there; refuses when it has roles and none of them is.</summary>
    private async Task CommentAsync(RuleEffect effect, long taskId, CancellationToken cancellationToken)
    {
        long[] mentionedIds = await ReadActiveAsync(effect.Roles, await access.RequireReadAsync(taskId, cancellationToken), cancellationToken);
        if (effect.Roles != RuleRoles.None && mentionedIds.Length == 0)
            throw new RefusedException(Refusal.RuleNobodyToMention);

        string mentions = string.Join(' ', mentionedIds.Select(personId => $"[]({new MentionLink(MentionKind.Person, personId).ToAddress()})"));
        string body = mentions.Length == 0 ? effect.Comment! : $"{mentions}\n\n{effect.Comment}";
        WrittenComment written = await comments.ReadAsync(new NewCommentForm { TaskId = taskId, Body = body }, cancellationToken);
        await changes.ChangeTasksAsync(written.TasksToHold, () => comments.AddAsync(written, cancellationToken), cancellationToken);
    }

    private Task FollowAsync(RuleEffect effect, long taskId, CancellationToken cancellationToken) =>
        changes.ChangeTaskAsReaderAsync(taskId, async task =>
        {
            long[] personIds = [.. effect.People?.Ids ?? [], .. await ReadActiveAsync(effect.Roles, task, cancellationToken)];
            if (!await following.AddAsync(taskId, personIds, cancellationToken))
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
