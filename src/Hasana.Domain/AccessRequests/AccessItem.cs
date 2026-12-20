namespace Hasana.Domain.AccessRequests;

/// <summary>A project or portfolio an Access request asks to read.</summary>
public readonly record struct AccessItem(AccessItemKind Kind, long Id);
