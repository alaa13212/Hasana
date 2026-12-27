using Hasana.Application.Intake;

namespace Hasana.Server.Client.Triage;

/// <summary>A list of Intake items on the page that shows what is triaged before the server answers.</summary>
public interface ITriageList
{
    /// <summary>The Intakes as they show now.</summary>
    IReadOnlyList<IntakeGroup> Groups { get; }

    /// <summary>Takes the item with <paramref name="taskId" /> off the list as <paramref name="change" /> does, goes on to the item after it, and says why when the change is refused.</summary>
    Task TakeOffAsync(long taskId, IntakeChange change);

    /// <summary>Shows <paramref name="change" />, which puts the item with <paramref name="taskId" /> back, and takes it back when it is refused, which the caller is told.</summary>
    Task PutBackAsync(long taskId, IntakeChange change);
}
