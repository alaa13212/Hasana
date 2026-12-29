using System.ComponentModel;
using Hasana.Application.Agents.Tools;

namespace Hasana.Application.Decisions;

/// <summary>What recording a decision made outside Hasana on a project asks.</summary>
public sealed class RecordDecisionForm : RecordedDecisionContentBase
{
    [Description("The project to record it on.")]
    [Needed]
    public long ProjectId { get; set; }
}
