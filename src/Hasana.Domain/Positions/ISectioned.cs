namespace Hasana.Domain.Positions;

/// <summary>Something that holds a place in a section, or among what sits in no section.</summary>
public interface ISectioned : IPositioned
{
    /// <summary>The id of the section it sits in; null for no section.</summary>
    long? SectionId { get; set; }
}
