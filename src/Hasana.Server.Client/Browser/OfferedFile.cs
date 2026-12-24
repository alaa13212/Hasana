namespace Hasana.Server.Client.Browser;

/// <summary>A file the person pasted, dropped or chose for a text, which the browser keeps under <paramref name="Key" /> until it is sent.</summary>
public sealed record OfferedFile(string Key, string Name, long Size);
