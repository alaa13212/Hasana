namespace Hasana.Domain.People;

/// <summary>A link that lets one person set the password of their password account until it expires or is used.</summary>
public interface IPasswordLink
{
    /// <summary>The person the link sets a password for.</summary>
    Person Person { get; }

    /// <summary>The person who must be an active workspace admin for the link to work; null when it depends on nobody.</summary>
    long? NeededAdminId { get; }

    /// <summary>Whether using the link ends the person's sessions and push in other browsers and their agent connections.</summary>
    bool ShouldEndOtherAccess { get; }

    /// <summary>Whether the link works only while <see cref="Person.HAS_OUTDATED_EMAIL" /> is not so for its person.</summary>
    bool IsCurrentEmailNeeded { get; }

    bool IsExpiredAt(DateTimeOffset now);
}
