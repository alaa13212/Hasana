using Hasana.Domain.Attachments;

namespace Hasana.Application.Drafts;

/// <summary>A file uploaded for a comment draft.</summary>
public sealed record DraftFileView(long Id, string Name, long Size)
{
    public static DraftFileView From(Attachment file) => new(file.Id, file.Name, file.Size);
}
