using Hasana.Application.Intake;

namespace Hasana.Server.Client.Components;

/// <summary>A person's request to decline the task named <paramref name="TaskName" /> in triage, answered in <paramref name="Form" />.</summary>
public sealed record TaskDecline(string TaskName, DeclineForm Form);
