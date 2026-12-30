namespace Hasana.Server.Client.Components;

/// <summary>When a date from today on falls, for a group of tasks.</summary>
public enum TaskGroupSpan
{
    Today,

    /// <summary>After today, in the current week.</summary>
    ThisWeek,

    /// <summary>In the week after the current one.</summary>
    NextWeek,

    /// <summary>After next week.</summary>
    Later,
}
