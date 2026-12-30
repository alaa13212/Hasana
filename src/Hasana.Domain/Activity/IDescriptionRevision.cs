namespace Hasana.Domain.Activity;

/// <summary>A description before a change and the one after it, as stored.</summary>
public interface IDescriptionRevision
{
    string Before { get; set; }

    string After { get; set; }

    /// <summary>Which writing of the description <see cref="After" /> is.</summary>
    int Version { get; set; }
}
