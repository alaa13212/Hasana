using Hasana.Application.WizardRounds;
using Hasana.Domain.WizardRounds;

namespace Hasana.Application.Agents;

/// <summary>What was read of a Wizard round for an agent: the round as its person sees it, how far <paramref name="People" /> are, and by person the answers they <paramref name="Finished" />.</summary>
public readonly record struct AgentWizardRoundReadout(long AttachmentId, long TaskId, WizardFileView File, IReadOnlyList<WizardProgress> People, IReadOnlyDictionary<long, WizardReplies> Finished);
