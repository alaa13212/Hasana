namespace Hasana.Application.Projects;

/// <summary>What editing a Status update asks: the whole of what it should now say.</summary>
public sealed class StatusUpdateEditForm : StatusUpdateContentBase
{
    public long StatusUpdateId { get; set; }
}
