namespace Hasana.Domain.People;

/// <summary>A link that lets one person set the password of their password account until it expires or is used.</summary>
public interface IPasswordLink
{
    /// <summary>The person the link sets a password for.</summary>
    Person Person { get; }

    bool IsExpiredAt(DateTimeOffset now);
}
