namespace Hasana.Server.Client.Browser;

/// <summary>A file offered for a text, and where it goes.</summary>
public sealed record FileToSend(OfferedFile File, FileDestination Destination);
