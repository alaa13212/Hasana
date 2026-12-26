namespace Hasana.Server.Client.Offline;

/// <summary>A copy as the browser gives it back.</summary>
/// <param name="Label">What the copy is, as <see cref="CopyLabel" /> reads it.</param>
/// <param name="Answer">The UTF-8 JSON of the answer.</param>
public sealed record KeptCopy(string? Label, byte[]? Answer);
