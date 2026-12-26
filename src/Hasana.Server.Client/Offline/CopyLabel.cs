using System.Text.Json;
using Hasana.Application.DeviceCopies;

namespace Hasana.Server.Client.Offline;

/// <summary>What a copy on this device is, read without its answer: when Hasana gave that and the <paramref name="Version" /> that wrote it.</summary>
/// <param name="Names">The projects and tasks it names; null when it may name something it tells no id of.</param>
public sealed record CopyLabel(DateTimeOffset At, string Version, CopiedItems? Names)
{
    /// <summary>The label stored as <paramref name="text" />; null when there is none, it cannot be read or another version of Hasana wrote it.</summary>
    public static CopyLabel? Read(string? text)
    {
        try
        {
            return text is not null && JsonSerializer.Deserialize<CopyLabel>(text) is { Version: { } version } label && version == StoredCopy.CURRENT ? label : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Whether the copy is recent enough at <paramref name="now" /> not to be read again; one from a later time is not.</summary>
    public bool IsFreshAt(DateTimeOffset now) => At <= now && now - At < DeviceCopies.FRESH_FOR;
}
