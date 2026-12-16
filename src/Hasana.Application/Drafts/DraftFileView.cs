namespace Hasana.Application.Drafts;

/// <summary>A file uploaded for a comment draft.</summary>
public sealed record DraftFileView(long Id, string Name, long Size);
