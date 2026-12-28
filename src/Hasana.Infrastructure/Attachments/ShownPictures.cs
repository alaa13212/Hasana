namespace Hasana.Infrastructure.Attachments;

/// <summary>Which of the pictures looked for are shown.</summary>
/// <param name="InTexts">The ids of those a saved text shows, whatever it belongs to, also when that is Deleted.</param>
/// <param name="InDrafts">The ids of those a draft shows.</param>
internal readonly record struct ShownPictures(long[] InTexts, long[] InDrafts);
