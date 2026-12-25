using Hasana.Application.Attachments;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>An attachment an agent reads: a link's address, or a file's name and size.</summary>
/// <param name="AddedBy">The name of the person who added it, or Outside for someone without an account.</param>
public sealed record AgentAttachment(long Id, string Name, string? Url, long Size, string AddedBy)
{
    private const string OUTSIDE = "Outside";

    /// <summary>The attachment as <paramref name="view" /> shows it.</summary>
    public static AgentAttachment From(AttachmentView view) => new(view.Id, view.Name, view.Url, view.Size, view.AddedBy?.Name ?? OUTSIDE);
}
