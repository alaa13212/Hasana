namespace Hasana.Server.Client.Offline;

/// <summary>A read about neither a project nor a task whose answer is stored on this device.</summary>
/// <param name="Label">What the copy is; null when it cannot be read.</param>
public sealed record StoredList(StoredRead Read, CopyLabel? Label);
