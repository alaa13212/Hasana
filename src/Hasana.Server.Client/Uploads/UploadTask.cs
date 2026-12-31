namespace Hasana.Server.Client.Uploads;

/// <summary>A task that files are attached to, and its name for telling of them elsewhere.</summary>
public sealed record UploadTask(long Id, string Name);
