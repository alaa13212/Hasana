namespace Hasana.Server.Client.Offline;

/// <summary>A read whose answer is stored on this device, with what the copy is.</summary>
/// <param name="Label">What the copy is; null when it cannot be read.</param>
public sealed record LabelledRead(StoredRead Read, CopyLabel? Label);
