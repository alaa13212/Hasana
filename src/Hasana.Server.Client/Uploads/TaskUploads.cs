using Hasana.Application.Attachments;
using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Uploads;

/// <summary><see cref="ITaskUploads" /> of this page.</summary>
internal sealed class TaskUploads(IBrowserFiles browser, IAttachmentService attachments, TimeProvider clock, ILogger<TaskUploads> logger) : ITaskUploads
{
    /// <summary>How long reading the size limit may take before a file counts as not sent.</summary>
    public static readonly TimeSpan ANSWER_LIMIT = TimeSpan.FromSeconds(5);

    public event EventHandler? Changed;

    public event EventHandler<UnseenFailure>? FailedUnseen;

    private readonly Dictionary<long, Queue> _queues = new();

    public bool IsSending => _queues.Values.Any(queue => queue.IsSending);

    public TaskUploadState Of(long taskId) => _queues.TryGetValue(taskId, out Queue? queue)
        ? new TaskUploadState([.. queue.Waiting], queue.Percent, new UntakenFiles([.. queue.Failed], queue.SizeLimit), queue.TakenCount)
        : TaskUploadState.NONE;

    public IDisposable Watch(UploadTask task)
    {
        Queue queue = QueueOf(task);
        queue.WatchCount++;
        return new Watching(() => Leave(queue));
    }

    public async Task SendAsync(UploadTask task, IReadOnlyList<OfferedFile> files)
    {
        if (files.Count == 0)
            return;

        Queue queue = QueueOf(task);
        if (!queue.IsSending)
            queue.Failed.Clear();

        queue.Waiting.AddRange(files);
        if (!queue.IsSending)
            queue.Sending = SendWaitingAsync(queue);

        Tell();
        await queue.Sending;
    }

    public void Fail(UploadTask task, IReadOnlyList<SentFile> files)
    {
        Queue queue = QueueOf(task);
        if (!queue.IsSending)
            queue.Failed.Clear();

        foreach (SentFile file in files)
            Fail(queue, file);

        Tell();
    }

    private async Task SendWaitingAsync(Queue queue)
    {
        queue.IsSending = true;
        queue.SizeLimit = 0;
        bool isMoreWaiting = true;
        while (isMoreWaiting)
        {
            SentFile sent = await SendAsync(queue, queue.Waiting[0]);
            queue.Waiting.RemoveAt(0);
            isMoreWaiting = queue.IsSending = queue.Waiting.Count > 0;
            queue.Percent = 0;
            if (sent.IsTaken)
                queue.TakenCount++;
            else
                Fail(queue, sent);

            Tell();
        }

        DropIfDone(queue);
    }

    private async Task<SentFile> SendAsync(Queue queue, OfferedFile file)
    {
        try
        {
            if (queue.SizeLimit == 0)
                queue.SizeLimit = await ReadSizeLimitAsync();

            FileDestination destination = FileDestination.For(new AttachmentPlace { TaskId = queue.Task.Id }, queue.SizeLimit);
            return await browser.SendOfferedAsync(new FileToSend(file, destination), percent => ShowProgress(queue, percent));
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Task uploads: sending a file failed or timed out for TaskId={TaskId}.", queue.Task.Id);
            return new SentFile(file.Name, file.Size);
        }
    }

    private async Task<long> ReadSizeLimitAsync()
    {
        using CancellationTokenSource limit = new(ANSWER_LIMIT, clock);
        return await attachments.GetSizeLimitAsync(limit.Token).WaitAsync(limit.Token);
    }

    private void ShowProgress(Queue queue, int percent)
    {
        queue.Percent = percent;
        Tell();
    }

    private void Fail(Queue queue, SentFile file)
    {
        queue.Failed.Add(file);
        if (queue.WatchCount == 0)
            FailedUnseen?.Invoke(this, new UnseenFailure(file, queue.Task));
    }

    private void Leave(Queue queue)
    {
        queue.WatchCount--;
        if (queue.WatchCount > 0)
            return;

        queue.Failed.Clear();
        DropIfDone(queue);
    }

    /// <summary>Forgets <paramref name="queue" /> once nothing in it is still to be sent, shown or told.</summary>
    private void DropIfDone(Queue queue)
    {
        if (queue is { WatchCount: 0, Waiting.Count: 0, Failed.Count: 0 })
            _queues.Remove(queue.Task.Id);
    }

    private Queue QueueOf(UploadTask task)
    {
        if (_queues.TryGetValue(task.Id, out Queue? known))
            return known;

        Queue queue = new(task);
        _queues[task.Id] = queue;
        return queue;
    }

    private void Tell() => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>The files on their way to one task, and what became of those before them.</summary>
    private sealed class Queue(UploadTask task)
    {
        public UploadTask Task { get; } = task;

        public List<OfferedFile> Waiting { get; } = new();

        public List<SentFile> Failed { get; } = new();

        /// <summary>Whether <see cref="Sending" /> has files left.</summary>
        public bool IsSending { get; set; }

        /// <summary>The sending of <see cref="Waiting" />.</summary>
        public Task Sending { get; set; } = System.Threading.Tasks.Task.CompletedTask;

        public int Percent { get; set; }

        /// <summary>The most bytes a file may be; 0 until it is read.</summary>
        public long SizeLimit { get; set; }

        public int TakenCount { get; set; }

        /// <summary>How many parts of the page show the task's uploads.</summary>
        public int WatchCount { get; set; }
    }

    /// <summary>Runs <paramref name="leave" /> the first time it is disposed.</summary>
    private sealed class Watching(Action leave) : IDisposable
    {
        private bool _isLeft;

        public void Dispose()
        {
            if (_isLeft)
                return;

            _isLeft = true;
            leave();
        }
    }
}
