namespace Hasana.Server.Client.Extensions;

/// <summary>A brand, a number or a code the page shows left to right and isolated, so a right-to-left sentence cannot reorder it.</summary>
/// <param name="Text">The text as it reads, already formatted for the culture.</param>
public sealed record LeftToRightText(string Text);
