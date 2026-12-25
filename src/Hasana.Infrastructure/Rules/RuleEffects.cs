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
