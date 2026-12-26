namespace Hasana.Domain.Deletion;

/// <summary>How long a deleted task, project, goal, Form, template, attachment or comment is kept before it is purged.</summary>
public static class DeletionRetention
{
    public const int DAYS = 30;

    /// <summary>When something deleted at <paramref name="deletedAt" /> is purged.</summary>
    public static DateTimeOffset PurgeAt(DateTimeOffset deletedAt) => deletedAt.AddDays(DAYS);

    /// <summary>The moment before which a deletion is old enough to purge at <paramref name="now" />.</summary>
    public static DateTimeOffset CutOff(DateTimeOffset now) => now.AddDays(-DAYS);
}
