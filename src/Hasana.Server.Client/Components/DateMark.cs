namespace Hasana.Server.Client.Components;

/// <summary>A day a calendar marks.</summary>
/// <param name="Name">What the day is, such as the Requested date.</param>
/// <param name="Class">The class that draws the mark.</param>
public sealed record DateMark(DateOnly Day, string Name, string Class);
