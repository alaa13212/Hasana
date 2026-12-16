namespace Hasana.Application.Sections;

/// <summary>A move to a place in a section, beside a neighbour there.</summary>
public interface INeighbourMove
{
    /// <summary>The id of the section the item goes to; null for no section.</summary>
    long? SectionId { get; }

    /// <summary>
    ///     The id of another task of the section, which the moved task lands before. With none, a task keeps its place in its own
    ///     section and goes last in another.
    /// </summary>
    long? NeighbourId { get; }

    /// <summary>Whether the task lands after the neighbour instead of before it.</summary>
    bool IsAfterNeighbour { get; }
}
