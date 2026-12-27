using System.Linq.Expressions;
using System.Text.Json.Serialization;
using Hasana.Domain;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>A tag as it shows on a task.</summary>
public sealed record TagSummary(long Id, string Name, TagColour Colour) : INamed
{
    /// <summary>The summary of a tag, as the database reads it.</summary>
    public static readonly Expression<Func<Tag, TagSummary>> FROM_TAG = tag => new TagSummary(tag.Id, tag.Name, tag.Colour);

    private static readonly Func<Tag, TagSummary> SUMMARY_OF = FROM_TAG.Compile();

    /// <summary>Whether the tag is still being made.</summary>
    [JsonIgnore]
    public bool IsBeingAdded => Id < 0;

    /// <summary>A tag that is still being made under <paramref name="name" />, told from the others by <paramref name="id" />, which is below zero.</summary>
    public static TagSummary BeingAdded(long id, string name) => new(id, name, default);

    /// <summary>The summary of a tag.</summary>
    public static TagSummary From(Tag tag) => SUMMARY_OF(tag);
}
