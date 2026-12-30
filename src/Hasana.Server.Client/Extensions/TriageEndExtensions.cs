using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>Words for a request that the reader no longer triages.</summary>
public static class TriageEndExtensions
{
    /// <summary>Why the reader no longer triages the request that is now <paramref name="task" />, null for one they may not read: who has it, that it left the Intake of the team with <paramref name="intakeTeamId" />, or that they may not triage it.</summary>
    public static string TriageEndOf(this IStringLocalizer<Strings> localizer, TaskDetail? task, long? intakeTeamId)
    {
        if (task is null)
            return localizer.Name(Refusal.NotInIntake);

        bool isForwarded = task.AssigneeTeam?.Id != intakeTeamId;
        if ((task.Assignee?.Name ?? (isForwarded ? task.AssigneeTeam?.Name : null)) is { } holder)
            return localizer["TaskLeftIntakeTo", holder.Isolated()];

        return localizer.Name(isForwarded || task.Status.IsClosed() ? Refusal.NotInIntake : Refusal.TriageNotAllowed);
    }
}
