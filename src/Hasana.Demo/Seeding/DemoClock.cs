namespace Hasana.Demo.Seeding;

/// <summary>The clock of a demo being filled, which stands where the seeding puts it.</summary>
internal sealed class DemoClock : TimeProvider
{
    public DateTimeOffset Now { get; set; }

    public override DateTimeOffset GetUtcNow() => Now;
}
