using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Localisation;

namespace Hasana.Infrastructure.DailyRoutines;

/// <summary>What a reminder of the Daily routine tells: the <paramref name="Steps" /> left in order, at least one, how many rows of the person's Inbox are New, and the <paramref name="Deadline" />, which is at <paramref name="EndsAt" />, for a person who reads <paramref name="Language" />.</summary>
internal sealed record DailyRoutineLeft(IReadOnlyList<DailyRoutineStep> Steps, int NewCount, TimeOnly Deadline, DateTimeOffset EndsAt, Language Language);
