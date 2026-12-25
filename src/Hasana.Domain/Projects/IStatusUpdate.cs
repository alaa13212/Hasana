namespace Hasana.Domain.Projects;

/// <summary>What Status updates have alike, whatever their statuses.</summary>
public interface IStatusUpdate
{
    long Id { get; }

    /// <summary>The current progress as stored: Rich text whose mentions name their items by id.</summary>
    string CurrentProgress { get; }

    /// <summary>What is next, stored as <see cref="CurrentProgress" /> is.</summary>
    string NextSteps { get; }

    DateTimeOffset PostedAt { get; }
}
