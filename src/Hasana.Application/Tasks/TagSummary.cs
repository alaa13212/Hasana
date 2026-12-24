using System.Linq.Expressions;
using Hasana.Domain;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A tag as it shows on a task.</summary>
public sealed record TagSummary(long Id, string Name, TagColour Colour) : INamed
{
    /// <summary>The summary of a tag, as the database reads it.</summary>
    public static readonly Expression<Func<Tag, TagSummary>> FROM_TAG = tag => new TagSummary(tag.Id, tag.Name, tag.Colour);
}
