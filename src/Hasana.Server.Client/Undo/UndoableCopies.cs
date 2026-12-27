using Hasana.Application.Deletion;
using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Shortcuts;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Undo;

internal sealed class UndoableCopies(ITaskCopyService copies, IDeletionService deletion, IUndoOffers offers, IShownBefore before, IShortcuts shortcuts, TimeProvider clock, IStringLocalizer<Strings> localizer) : IUndoableCopies
{
    public RowChange ChangeOf(TaskDetail task)
    {
        DateOnly today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        TaskRow copy = TaskRow.BeingAdded(-clock.GetUtcNow().UtcTicks, NameOf(task)).AssignedTo(task.Assignee, null);
        return RowChange.CopyOf(task.Id, task.DueDate >= today ? copy.Dated(task.StartDate >= today ? task.StartDate : null, task.DueDate) : copy);
    }

    public async Task<long> DuplicateAsync(TaskDetail task)
    {
        Task<long> copying = copies.DuplicateAsync(new DuplicateTaskForm { TaskId = task.Id, Name = NameOf(task) }, CancellationToken.None);
        offers.Offer(UndoOffer.OfArrangement(localizer["DuplicatedNamed", task.Name.Isolated()], async () => await deletion.DeleteTaskAsync(await copying, CancellationToken.None)) with
        {
            OnUndo = async undoing =>
            {
                long copyId = await copying;
                before.Follow(new SentRowChange(RowChange.RemovalOf(copyId), undoing), null);
                if (shortcuts.OpenTask is { } open && open.TaskId == copyId)
                    await open.CloseAsync();
            },
        });
        return await copying;
    }

    private string NameOf(TaskDetail task) => localizer.CopyNameOf(task.Name, TaskItem.MAX_NAME_LENGTH);
}
