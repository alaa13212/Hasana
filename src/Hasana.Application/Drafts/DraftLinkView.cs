using Hasana.Domain.Drafts;

namespace Hasana.Application.Drafts;

/// <summary>A link on a comment draft; <c>Name</c> is empty when the address is shown.</summary>
public sealed record DraftLinkView(string Url, string Name)
{
    public static DraftLinkView From(DraftLink link) => new(link.Url, link.Name);
}
