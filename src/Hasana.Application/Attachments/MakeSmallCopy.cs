namespace Hasana.Application.Attachments;

/// <summary>The job that makes the small copy of the picture under <paramref name="Key" />, queued once more to reach attachments copied meanwhile.</summary>
/// <param name="Key">The storage key of the picture.</param>
public sealed record MakeSmallCopy(string Key);
