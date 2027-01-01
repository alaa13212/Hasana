namespace Hasana.Server.Client.Components;

/// <summary>A line found in the filter menu that the person takes.</summary>
/// <param name="Words">The words that found it.</param>
/// <param name="IsByEnter">Whether Enter in the box took it, and not a press on the line.</param>
public sealed record FilterTaken(FilterMenuOption Option, string Words, bool IsByEnter);
