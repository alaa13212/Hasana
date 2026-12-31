using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Uploads;

/// <summary>A file that was not attached to <paramref name="Task" /> while no part of the page showed the task's uploads.</summary>
public sealed record UnseenFailure(SentFile File, UploadTask Task);
