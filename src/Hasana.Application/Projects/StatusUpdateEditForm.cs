namespace Hasana.Application.Projects;

/// <summary>What editing a Status update asks: the whole of what it should now say, and what the caller saw it say.</summary>
public sealed class StatusUpdateEditForm : StatusUpdateContentBase
{
    public long StatusUpdateId { get; set; }

    /// <summary>What the update said when the caller read it.</summary>
    public StatusUpdateContent Previous { get; set; } = new(default, string.Empty, string.Empty, string.Empty);
}
