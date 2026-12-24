// ReSharper disable NotAccessedPositionalProperty.Global -- the script reads these, not this code.

namespace Hasana.Server.Client.Browser;

/// <summary>A name put on the clipboard as a link to <paramref name="Address" />.</summary>
public sealed record CopiedLink(string Name, string Address);
