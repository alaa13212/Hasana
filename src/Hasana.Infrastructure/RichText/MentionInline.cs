using Markdig.Syntax.Inlines;

namespace Hasana.Infrastructure.RichText;

/// <summary>A <c>hasana:</c> link settled to the current name of the item it names.</summary>
internal sealed class MentionInline(LinkedItem item) : LeafInline
{
    public LinkedItem Item { get; } = item;
}
