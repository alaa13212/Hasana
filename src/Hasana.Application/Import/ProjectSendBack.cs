using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>The project whose row is sent back, and the note that says why.</summary>
public sealed class ProjectSendBack
{
    public long ProjectId { get; set; }

    [RequiredText(Refusal.MissingSendBackNote, ProjectMapping.MAX_NOTE_LENGTH)]
    public string Note { get; set; } = string.Empty;
}
