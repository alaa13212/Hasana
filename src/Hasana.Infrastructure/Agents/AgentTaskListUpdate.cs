using Hasana.Application.Agents;
using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Selections;
using Hasana.Infrastructure.Shifting;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentTaskListUpdate(ISelectionService selections, ISelectionReader reader, ITaskHands hands, IDateShifts shifts, IWorkChanges changes) : IAgentTaskListUpdate
{
    /// <remarks>Holds the project, if a section of it is named, and then the tasks with those their acceptance may shift, before the first part is made.</remarks>
    public async Task UpdateAsync(AgentTaskUpdate update, CancellationToken cancellationToken)
    {
        if (update.IsForOneTaskOnly)
            throw new RefusedException(Refusal.AgentChangeForOneTaskOnly);

        long[] ids = SelectedTasks.IdsOf(update.TaskIds ?? []);
        await changes.ChangeTogetherAsync(async () =>
        {
            SelectionMoveForm? move = await MoveOfAsync(ids, update, cancellationToken);
            if (move is null)
                await ChangeHeldAsync();
            else
                await changes.ChangeProjectAsync(move.ProjectId, ChangeHeldAsync, cancellationToken);

            Task ChangeHeldAsync() => shifts.ChangeWithDependentsAsync(new ShiftRoots(ids, () => FindPushedLaterAsync(ids, update, cancellationToken)), _ => ChangeEachPartAsync(new HeldUpdate(update, ids, move), cancellationToken), cancellationToken);
        }, cancellationToken);
    }

    /// <summary>Makes each part of <paramref name="held" />, and then refuses with the tasks that any of them was refused for or, with none, for the first choice refused.</summary>
    private async Task ChangeEachPartAsync(HeldUpdate held, CancellationToken cancellationToken)
    {
        AgentTaskUpdate update = held.Update;
        SelectedTasks tasks = await reader.ReadAsync(held.Ids, cancellationToken);
        SelectedTasks.RefuseWhenBlocked(tasks.BlockingBy(_ => null));
        List<Func<Task>> parts = [() => AssignAsync(tasks, update, cancellationToken)];
        if (held.Move is { } move)
            parts.Add(() => selections.MoveAsync(move, cancellationToken));

        parts.AddRange(await ListTagPartsAsync(tasks, update, cancellationToken));
        parts.AddRange(await ListFieldPartsAsync(tasks, update, cancellationToken));
        List<BlockingTask> blocking = [];
        RefusedException? choiceRefused = null;
        foreach (Func<Task> part in parts)
        {
            try
            {
                await part();
            }
            catch (SelectionRefusedException refused)
            {
                blocking.AddRange(refused.Tasks);
            }
            catch (RefusedException refused)
            {
                choiceRefused ??= refused;
            }
        }

        SelectedTasks.RefuseWhenBlocked(blocking.Distinct().ToList());
        if (choiceRefused is not null)
            throw choiceRefused;
    }

    /// <summary>The ids of the tasks that giving them to a person may accept from an Intake with a later Due date.</summary>
    private async Task<long[]> FindPushedLaterAsync(long[] ids, AgentTaskUpdate update, CancellationToken cancellationToken) =>
        update.AssigneeId is null ? [] : await hands.FindPushedByAcceptingAsync((await reader.ReadAsync(ids, cancellationToken)).Readable.Values.ToList(), update.DueDate, cancellationToken);

    /// <summary>The move to the section <paramref name="update" /> names, in the project it names or the only one all the tasks share; null when it names none.</summary>
    private async Task<SelectionMoveForm?> MoveOfAsync(long[] ids, AgentTaskUpdate update, CancellationToken cancellationToken)
    {
        if (update.SectionId is not { } sectionId)
            return null;

        SelectedTasks tasks = await reader.ReadAsync(ids, cancellationToken);
        SelectedTasks.RefuseWhenBlocked(tasks.BlockingBy(_ => null));
        SelectedProjects projects = await reader.ReadProjectsAsync(tasks, cancellationToken);
        IReadOnlyList<long> shared = update.ProjectId is { } named ? [named] : projects.SharedIds;
        if (shared.Count != 1)
            SelectedTasks.RefuseWhenBlocked(tasks.BlockingBy(_ => Refusal.TaskNotInProject));

        if (projects.Listed.ContainsKey(shared[0]) && !projects.WorkedIds.Contains(shared[0]))
            SelectedTasks.RefuseWhenBlocked(tasks.BlockingBy(_ => Refusal.ProjectChangeNotAllowed));

        return new SelectionMoveForm { TaskIds = [.. ids], ProjectId = shared[0], SectionId = sectionId.UnlessNone() };
    }

    /// <summary>Gives the tasks to the person <paramref name="update" /> names, who must be in the team of each, and refuses a team that is not theirs already and a Due date for a task that is not assigned out of an Intake.</summary>
    private async Task AssignAsync(SelectedTasks tasks, AgentTaskUpdate update, CancellationToken cancellationToken)
    {
        if (update.TeamId is { } teamId)
            SelectedTasks.RefuseWhenBlocked(tasks.BlockingBy(task => task.AssigneeTeamId == teamId ? null : Refusal.AgentHandOffNotAllowed));

        if (update.DueDate is not null)
            SelectedTasks.RefuseWhenBlocked(tasks.BlockingBy(task => update.AssigneeId is not null && task.IsInIntake ? null : Refusal.AgentDueDateOnlyFromIntake));

        if (update.AssigneeId is not { } personId)
            return;

        SelectedRights rights = await reader.ReadRightsAsync(tasks, cancellationToken);
        IReadOnlySet<long> theirTeams = await hands.FindTeamsTakingAsync(personId, tasks.Readable.Values.Select(task => task.AssigningTeamId).Distinct().ToArray(), cancellationToken);
        SelectedTasks.RefuseWhenBlocked(tasks.BlockingBy(task => task.AssigneeId == personId
            ? null
            : rights.RefusalOf(task, SelectionAction.Assign) ?? (theirTeams.Contains(task.AssigningTeamId) ? null : Refusal.AssigneeNotInTeam)));
        await selections.AssignAsync(new SelectionAssignmentForm { TaskIds = [.. tasks.Ids], PersonId = personId, DueDate = update.DueDate }, cancellationToken);
    }

    /// <summary>One change for each tag <paramref name="update" /> takes off or puts on; that of a tag to put on is refused when no project of the tasks lists it.</summary>
    private async Task<IReadOnlyList<Func<Task>>> ListTagPartsAsync(SelectedTasks tasks, AgentTaskUpdate update, CancellationToken cancellationToken)
    {
        if ((update.AddTags?.Count ?? 0) + (update.RemoveTags?.Count ?? 0) == 0)
            return [];

        IReadOnlyList<TagSummary> listed = (await reader.ReadTagsAsync(tasks, cancellationToken)).Listed;
        List<Func<Task>> parts = [];
        foreach (TagSummary tag in (update.RemoveTags ?? []).Select(FindListed).OfType<TagSummary>())
            parts.Add(() => selections.RemoveTagAsync(FormOf(tag), cancellationToken));

        foreach (string name in update.AddTags ?? [])
        {
            parts.Add(() => FindListed(name) is { } tag
                ? selections.AddTagAsync(FormOf(tag), cancellationToken)
                : throw new RefusedException(Refusal.UnknownTag));
        }

        return parts;

        TagSummary? FindListed(string name) => listed.FirstOrDefault(tag => tag.Name.IsSameName(name));

        SelectionTagForm FormOf(TagSummary tag) => new() { TaskIds = [.. tasks.Ids], TagId = tag.Id };
    }

    /// <summary>One change for each field value <paramref name="update" /> sets; that of a field of none of their projects is refused for every task.</summary>
    private async Task<IReadOnlyList<Func<Task>>> ListFieldPartsAsync(SelectedTasks tasks, AgentTaskUpdate update, CancellationToken cancellationToken)
    {
        if (update.Fields is not { Count: > 0 } values)
            return [];

        SelectedProjects projects = await reader.ReadProjectsAsync(tasks, cancellationToken);
        IReadOnlyList<SelectionField> listed = await reader.ReadFieldsAsync(projects.Listed.Keys.ToList(), cancellationToken);
        List<Func<Task>> parts = [];
        foreach (AgentFieldChange change in values)
        {
            if (listed.FirstOrDefault(field => field.Field.Id == change.FieldId) is not { } found)
            {
                parts.Add(() => throw new SelectionRefusedException(tasks.BlockingBy(_ => Refusal.FieldNotOnTask)));
                continue;
            }

            parts.Add(() =>
            {
                SelectionFieldForm form = change.AnswerFor<SelectionFieldForm>(found.Field);
                form.TaskIds = [.. tasks.Ids];
                return selections.SetFieldValueAsync(form, cancellationToken);
            });
        }

        return parts;
    }

    /// <summary>What <paramref name="Update" /> asks of the tasks with <paramref name="Ids" />, which are held, and the move to a section it asks; null for none.</summary>
    private readonly record struct HeldUpdate(AgentTaskUpdate Update, long[] Ids, SelectionMoveForm? Move);
}
