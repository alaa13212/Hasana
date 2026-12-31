using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Uploads;

/// <summary>The files on their way to tasks as attachments, which go on whatever page or task the person opens meanwhile.</summary>
public interface ITaskUploads
{
    /// <summary>Raised when what <see cref="Of" /> or <see cref="IsSending" /> answers changes.</summary>
    event EventHandler? Changed;

    /// <summary>Raised with each file that was not attached while nothing watched its task.</summary>
    event EventHandler<UnseenFailure>? FailedUnseen;

    /// <summary>Whether any file is on its way or waits for its turn.</summary>
    bool IsSending { get; }

    TaskUploadState Of(long taskId);

    /// <summary>Notes that the page shows the uploads of <paramref name="task" /> until the answer is disposed, which forgets the failures shown.</summary>
    IDisposable Watch(UploadTask task);

    /// <summary>Attaches <paramref name="files" /> to <paramref name="task" /> one after another, after those on their way to it; ends once none is.</summary>
    Task SendAsync(UploadTask task, IReadOnlyList<OfferedFile> files);

    /// <summary>Notes files for <paramref name="task" /> that the browser could not take.</summary>
    void Fail(UploadTask task, IReadOnlyList<SentFile> files);
}
