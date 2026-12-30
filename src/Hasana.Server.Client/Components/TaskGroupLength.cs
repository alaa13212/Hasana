namespace Hasana.Server.Client.Components;

/// <summary>How long a duration is, for a group of tasks: each up to and with its last hour, past the one before.</summary>
public enum TaskGroupLength
{
    UpToOneHour,

    UpToFourHours,

    UpToEightHours,

    UpToFortyHours,

    /// <summary>Past 40 hours.</summary>
    Longer,
}
