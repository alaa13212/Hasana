using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Uploads;

/// <summary>Where the uploads of one task stand: the files on their way, how many percent of the first of them were sent, those not taken and how many were.</summary>
public sealed record TaskUploadState(IReadOnlyList<OfferedFile> Waiting, int Percent, UntakenFiles Untaken, int TakenCount)
{
    /// <summary>A task with no uploads.</summary>
    public static TaskUploadState NONE { get; } = new([], 0, UntakenFiles.NONE, 0);
}
