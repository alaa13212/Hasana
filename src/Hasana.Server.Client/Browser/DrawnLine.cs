namespace Hasana.Server.Client.Browser;

/// <summary>A line a person drew from one task's bar onto another's, and where on the screen it ended, in pixels from its top left corner.</summary>
public sealed record DrawnLine(long FromTaskId, long ToTaskId, double X, double Y);
