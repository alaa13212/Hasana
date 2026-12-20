namespace Hasana.Application.Decisions;

/// <summary>What recording a decision made outside Hasana on a project asks.</summary>
public sealed class RecordDecisionForm : RecordedDecisionContentBase
{
    public long ProjectId { get; set; }
}
