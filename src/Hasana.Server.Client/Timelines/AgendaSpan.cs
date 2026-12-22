using Hasana.Domain.Extensions;

namespace Hasana.Server.Client.Timelines;

/// <summary>The days a task runs in one week of a Timeline's agenda.</summary>
/// <param name="FirstDay">The first of them, counted from 0 on the day the week starts.</param>
/// <param name="Days">How many they are.</param>
public readonly record struct AgendaSpan(int FirstDay, int Days)
{
    /// <summary>The style that puts the task's bar on these days.</summary>
    public string Place => $"--day: {FirstDay.ToInvariantString()}; --days: {Days.ToInvariantString()}";
}
