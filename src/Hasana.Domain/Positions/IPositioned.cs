namespace Hasana.Domain.Positions;

/// <summary>Something that holds a place in an ordered list, counting from 1.</summary>
public interface IPositioned
{
    int Position { get; set; }
}
