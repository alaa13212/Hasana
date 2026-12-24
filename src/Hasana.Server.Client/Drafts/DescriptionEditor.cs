using Hasana.Application.Drafts;
using Hasana.Application.Tasks;
using Hasana.Domain.Drafts;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Forms;

namespace Hasana.Server.Client.Drafts;

/// <summary>The editing of one task's description: what the editor holds, whether it is open, the person's draft and what others changed meanwhile.</summary>
public sealed class DescriptionEditor : IAsyncDisposable
{
    private readonly ITaskService _tasks;
    private readonly LiveGuard<string> _guard = new();
    private TaskDetail? _task;
    private string _stored = string.Empty;
    private string _sent = string.Empty;
    private bool _isOpened;

    /// <summary>What the editor holds and the description it replaces.</summary>
    public TaskDescriptionForm Form { get; }

    /// <summary>The autosave of the person's draft.</summary>
    public DraftKeeper Draft { get; }

    /// <summary>Whether someone else changed the description since what the editor holds was started.</summary>
    public bool IsOvertaken { get; private set; }

    /// <summary>Whether the description changed before the draft was restored, not while the person typed.</summary>
    public bool IsDraftOutdated { get; private set; }

    /// <summary>Whether the description shows in its editor: the person opened it, or something typed or changed there still has to be settled.</summary>
    public bool IsOpen => _isOpened || IsOvertaken || Draft.IsKeptOrRefused || Draft.IsUnread;

    /// <summary>Whether leaving the editor sends and closes it: neither a draft nor another person's change stands.</summary>
    public bool IsSentOnLeave => Draft.Version == 0 && !IsOvertaken;

    /// <param name="changed">Draws the editor again after an autosave.</param>
    public DescriptionEditor(long taskId, ITaskService tasks, IDraftService drafts, TimeProvider clock, Func<Task> changed)
    {
        _tasks = tasks;
        Form = new TaskDescriptionForm { TaskId = taskId };
        DraftQuery query = new() { TaskId = taskId, Kind = DraftKind.Description };
        Draft = new DraftKeeper(new DraftEditor(query, Snapshot, Show, Reset, changed), drafts, clock);
    }

    public ValueTask DisposeAsync() => Draft.DisposeAsync();

    /// <summary>
    ///     Takes a fresh read of the task; null when the person can no longer see it. What is being typed stays, beside a description
    ///     someone else changed; it goes with the right to edit, and the draft comes back with that right.
    /// </summary>
    public async Task ReadAsync(TaskDetail? task)
    {
        bool isNewlyEditable = _task is not { CanEdit: true };
        _task = task;
        if (task is not { CanEdit: true })
        {
            Draft.Stop();
            _isOpened = false;
            Reset();
            return;
        }

        if (isNewlyEditable)
        {
            Reset();
            await Draft.RestoreAsync();
            if (_task is not { CanEdit: true })
                Draft.Stop();

            return;
        }

        if (task.StoredDescription == _stored)
            return;

        if (_guard.ShouldFill(task.Description, Form.Description))
        {
            Reset();
            Draft.Restart();
            return;
        }

        Form.PreviousDescription = task.Description;
        _stored = task.StoredDescription;
        IsOvertaken = true;
        IsDraftOutdated = false;
    }

    /// <summary>Opens the editor for typing.</summary>
    public void Open() => _isOpened = true;

    /// <summary>Shows what another tab or device did to the draft.</summary>
    public Task FollowAsync() => _task is { CanEdit: true } ? Draft.FollowAsync() : Task.CompletedTask;

    /// <summary>Saves the description; one that was only looked at is left as it is.</summary>
    public Task SaveAsync()
    {
        _sent = Form.Description;
        return IsSentOnLeave && Form.Description == Form.PreviousDescription
            ? Task.CompletedTask
            : Draft.PostAsync(() => _tasks.DescribeTaskAsync(Form, CancellationToken.None));
    }

    /// <summary>Puts a picture or audio file at the end of the draft, for a text that left the page before the file was sent.</summary>
    public Task KeepLateAsync(SentFile file) => file.Markdown is { } markdown ? Draft.ChangeLateAsync(() => Form.Description = Form.Description.AppendWord(markdown)) : Task.CompletedTask;

    /// <summary>
    ///     Closes the editor after a save, once <paramref name="reload" /> has brought in what the server kept. What was typed since the save
    ///     was sent stays, in the open editor.
    /// </summary>
    public async Task FinishAsync(Func<Task> reload)
    {
        try
        {
            await reload();
        }
        catch
        {
            Draft.Finish();
            throw;
        }

        string typed = Form.Description;
        bool isTypedOn = _task is { CanEdit: true } task && typed != _sent && typed != task.Description;
        Reset();
        _isOpened = isTypedOn;
        Draft.Finish();
        if (!isTypedOn)
            return;

        Form.Description = typed;
        Draft.Notice();
    }

    /// <summary>Fills the editor with the task's description, or empties it when the task is out of sight.</summary>
    private void Reset()
    {
        Form.Description = _task?.Description ?? string.Empty;
        Form.PreviousDescription = Form.Description;
        _guard.Filled(Form.Description);
        _stored = _task?.StoredDescription ?? string.Empty;
        IsOvertaken = false;
    }

    /// <summary>Puts the person's draft in the editor and opens it; nothing when the right to edit went while the draft was read.</summary>
    private void Show(DraftView draft)
    {
        if (_task is not { CanEdit: true } task)
            return;

        Form.Description = draft.Text;
        Form.PreviousDescription = task.Description;
        IsOvertaken = draft.IsDescriptionChanged;
        IsDraftOutdated = draft.IsDescriptionChanged;
        _isOpened = true;
    }

    private SaveDraftForm Snapshot() => new() { TaskId = Form.TaskId, Kind = DraftKind.Description, Text = Form.Description };
}
