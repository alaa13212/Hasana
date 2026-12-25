namespace Hasana.Server.Client.Offline;

/// <summary>Collects how old the copies are that a screen's read was answered with.</summary>
public sealed class CopyReading
{
    private static readonly AsyncLocal<CopyReading?> CURRENT = new();

    /// <summary>When the oldest copy read was made; null when Hasana answered everything.</summary>
    public DateTimeOffset? CopiedAt { get; private set; }

    /// <summary>Collects for the reads that the calling method makes from here on.</summary>
    public static CopyReading Start() => CURRENT.Value = new CopyReading();

    /// <summary>Notes that the read under way was answered with a copy made at <paramref name="at" />.</summary>
    public static void Note(DateTimeOffset at)
    {
        if (CURRENT.Value is { } reading && (reading.CopiedAt is not { } oldest || at < oldest))
            reading.CopiedAt = at;
    }
}
