namespace Hasana.Server.Client.Offline;

/// <summary>A copy as the browser stores it.</summary>
/// <param name="Label">What the copy is, read without its text.</param>
/// <param name="Owner">Whom the copies have to belong to for it to be stored.</param>
public sealed record OwnedCopy(string Key, string Text, string Label, string Owner);
