using Hasana.Application.Validation;

namespace Hasana.Application.Projects;

/// <summary>What editing a Status update of a project or a goal asks: the whole of what it should now say, and what the caller saw it say.</summary>
public abstract class StatusUpdateEditFormBase<TValue> : StatusUpdateContentBase<TValue>, ICompositeForm where TValue : struct, Enum
{
    public long StatusUpdateId { get; set; }

    /// <summary>What the update said when the caller read it.</summary>
    public StatusUpdateContent<TValue> Previous { get; set; } = new(default, string.Empty, string.Empty, string.Empty);

    IEnumerable<object> ICompositeForm.Parts => [Previous];
}
