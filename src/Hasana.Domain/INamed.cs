namespace Hasana.Domain;

/// <summary>An entity with an id and a name a person typed.</summary>
public interface INamed
{
    long Id { get; }

    string Name { get; }
}
