namespace Hasana.Server.Client.Timelines;

/// <summary>The link a person picked on a Timeline, by its element id, and where on the screen, in pixels from its top left corner.</summary>
public sealed record TimelineLinkPick(string LinkId, double X, double Y);
