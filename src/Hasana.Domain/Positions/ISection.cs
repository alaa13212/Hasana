namespace Hasana.Domain.Positions;

/// <summary>A named group, in the order its owner lists its sections.</summary>
public interface ISection : IPositioned
{
    long Id { get; }

    string Name { get; set; }
}
