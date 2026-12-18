using Hasana.Application.Attachments;

namespace Hasana.Application.Agents;

/// <summary>An attachment an agent reads: a link's address, or a file's name and size.</summary>
public sealed record AgentAttachment(long Id, string Name, string? Url, long Size, string AddedBy)
{
    /// <summary>The attachment as <paramref name="view" /> shows it.</summary>
    public static AgentAttachment From(AttachmentView view) => new(view.Id, view.Name, view.Url, view.Size, view.AddedBy.Name);
}
