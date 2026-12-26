using Hasana.Domain;

namespace Hasana.Application.Teams;

/// <summary>A project or portfolio in a list of every one of its kind.</summary>
public interface IDirectoryItem : INamed
{
    /// <summary>The id of the team that owns it.</summary>
    long TeamId { get; }

    string TeamName { get; }

    /// <summary>Whether the caller has to do with it.</summary>
    bool IsYours { get; }
}
