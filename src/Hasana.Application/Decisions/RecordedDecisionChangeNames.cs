namespace Hasana.Application.Decisions;

/// <summary>Names the tasks and earlier decisions entries of a Recorded decision's history change, as one reader sees them.</summary>
public readonly record struct RecordedDecisionChangeNames(Func<long, RecordedDecisionTaskView> TaskOf, SupersededNames Earlier);
