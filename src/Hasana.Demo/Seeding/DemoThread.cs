namespace Hasana.Demo.Seeding;

/// <summary>What happened to one thing of the demo, each deed after the one before it.</summary>
internal sealed class DemoThread(DemoScript script, DateTimeOffset start)
{
    private static readonly TimeSpan STEP = TimeSpan.FromMinutes(6);

    /// <summary>The moment of the last deed.</summary>
    public DateTimeOffset Last { get; private set; } = start;

    /// <summary>Adds <paramref name="deed" /> on <paramref name="day" />, or right after the last one when that was later.</summary>
    public void On(int day, DemoDeed deed)
    {
        DateTimeOffset moment = script.Days.MomentOf(day);
        DateTimeOffset least = Last + STEP;
        Last = moment > least ? moment : least < script.Days.Now ? least : script.Days.Now;
        script.Add(Last, deed);
    }

    /// <summary>Adds <paramref name="deed" /> at the moment of the last one.</summary>
    public void Then(DemoDeed deed) => script.Add(Last, deed);
}
