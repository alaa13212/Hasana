namespace Hasana.Application.Activity;

/// <summary>What is read beside a comment an agent wrote: where it stands, and its start in plain words.</summary>
public readonly record struct AgentCommentReadout(AgentActionPlace Place, string Start);
