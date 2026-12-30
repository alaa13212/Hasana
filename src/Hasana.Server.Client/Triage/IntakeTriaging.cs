using Hasana.Application.Intake;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Shortcuts;
using Hasana.Server.Client.Undo;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Triage;

internal sealed class IntakeTriaging(ITaskService tasks, IIntakeService intake, IUndoOffers offers, IShortcuts shortcuts, IStringLocalizer<Strings> localizer) : ITriage
{
    private readonly Dictionary<long, string> _reasons = [];
    private ITriageList? _list;

    public void Follow(ITriageList list) => _list = list;

    public void Leave(ITriageList list)
    {
        if (_list == list)
            _list = null;
    }

    public string ReasonFor(long taskId) => _reasons.GetValueOrDefault(taskId, string.Empty);

    public Task AcceptAsync(TriagedTask task, AssignTaskForm form)
    {
        AssignTaskForm accepting = new() { TaskId = task.Id, PersonId = form.PersonId, TeamId = form.TeamId, StartDate = form.StartDate, DueDate = form.DueDate, IsNoticeHeld = true };
        return RunAsync(task, new Move(accepting.PersonId, async () => UndoOffer.OfAssignment(task.Name, await tasks.AssignTaskAsync(accepting, CancellationToken.None))));
    }

    public Task ClaimAsync(TriagedTask task, long? personId) => RunAsync(task, new Move(personId, async () =>
    {
        await intake.ClaimAsync(task.Id, CancellationToken.None);
        shortcuts.Say(localizer["ClaimedNamed", task.Name.Isolated()]);
        return null;
    }));

    public Task ForwardAsync(TriagedTask task, long teamId) => RunAsync(task, new Move(null, async () =>
        UndoOffer.OfAssignment(task.Name, await intake.ForwardAsync(new SendToTeamForm { TaskId = task.Id, TeamId = teamId, IsNoticeHeld = true }, CancellationToken.None))));

    public Task MergeAsync(TriagedTask task, SearchSuggestion original) => RunAsync(task, new Move(null, async () =>
    {
        StatusChangeResult merged = await intake.MergeAsync(new MergeDuplicateForm { TaskId = task.Id, OriginalId = original.Id, IsNoticeHeld = true }, CancellationToken.None);
        return UndoOffer.OfStatus(task.Name, merged) with { Words = localizer["TaskMergedInto", original.Name.Isolated()] };
    }));

    public Task DeclineAsync(TriagedTask task, string reason)
    {
        _reasons[task.Id] = reason;
        return RunAsync(task, new Move(null, async () =>
        {
            StatusChangeResult declined = await intake.DeclineAsync(new DeclineForm { TaskId = task.Id, Reason = reason, IsNoticeHeld = true }, CancellationToken.None);
            _reasons.Remove(task.Id);
            return UndoOffer.OfStatus(task.Name, declined);
        }));
    }

    /// <summary>Takes <paramref name="task" /> off the list while <paramref name="move" /> is sent, and shows the offer to undo that when there is one.</summary>
    private Task RunAsync(TriagedTask task, Move move)
    {
        if (_list is not { } list || IntakePlace.Find(list.Groups, task.Id)?.LeftFor(move.AssigneeId) is not { } place)
            return SendAsync(move, offer => offer);

        return list.TakeOffAsync(task.Id, new IntakeChange(place.TakeFrom, () => SendAsync(move, offer => offer with { OnUndo = undoing => PutBackAsync(place, undoing) })));
    }

    private async Task SendAsync(Move move, Func<UndoOffer, UndoOffer> asOffered)
    {
        if (await move.SendAsync() is { UndoToken: not null } offer)
            offers.Offer(asOffered(offer));
    }

    /// <summary>Puts an item back where <paramref name="place" /> says, on the list that shows by now, while <paramref name="undoing" /> undoes what took it off.</summary>
    private Task PutBackAsync(IntakePlace place, Task undoing) => _list?.PutBackAsync(place.Row.Id, new IntakeChange(place.PutBackIn, () => undoing)) ?? undoing;

    /// <summary>What sends an item out of an Intake and gives the offer to undo it, null for none, and the id of the person it goes to; null for nobody.</summary>
    private readonly record struct Move(long? AssigneeId, Func<Task<UndoOffer?>> SendAsync);
}
