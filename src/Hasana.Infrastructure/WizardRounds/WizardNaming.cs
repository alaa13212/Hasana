using Hasana.Domain.Tasks;
using Hasana.Domain.WizardRounds;

namespace Hasana.Infrastructure.WizardRounds;

/// <summary>A round of a task, with the ids of the people named to answer it.</summary>
internal readonly record struct WizardNaming(TaskItem Task, TaskWizardRound Round, long[] PersonIds);
