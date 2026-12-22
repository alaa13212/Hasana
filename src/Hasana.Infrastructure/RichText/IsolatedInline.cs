using Hasana.Domain.Localisation;
using Markdig.Syntax.Inlines;

namespace Hasana.Infrastructure.RichText;

/// <summary>A part of a line that keeps a direction of its own and leaves the text around it alone.</summary>
internal sealed class IsolatedInline(TextDirection direction) : ContainerInline
{
    public TextDirection Direction { get; } = direction;
}
