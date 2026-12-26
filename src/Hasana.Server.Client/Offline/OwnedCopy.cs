namespace Hasana.Server.Client.Offline;

/// <summary>A copy as the browser stores it for <paramref name="Owner" />, whom the copies have to belong to: its label and its UTF-8 JSON.</summary>
/// <param name="Label">What the copy is, read without its answer.</param>
public sealed record OwnedCopy(string Key, string Label, byte[] Answer, string Owner);
