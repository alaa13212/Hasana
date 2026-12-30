using Hasana.Application.Refusals;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Organisations;

namespace Hasana.Application.Validation;

/// <summary>The answer is the organisation settings with a time zone, a work week, a listed default language, and lists of Due date reason presets and of the teams, steps and Skip dates of the Daily routine, or those of a Daily check with a listed language and all its lists.</summary>
public sealed class CompleteSettingsAttribute() : RefusalAttributeBase(Refusal.IncompleteSettingsBefore)
{
    public override bool IsValid(object? value) => value switch
    {
        OrganisationSettingValues { TimeZone.Length: > 0, WorkWeek.Count: > 0, DefaultLanguage: not null, DueDateReasonPresets: not null, DailyRoutineTeamIds: not null, DailyRoutineSteps: not null, DailyRoutineSkipDates: not null } => true,
        DailyCheckValues { Language: not null, LeftOut: { } leftOut, LeaveEmoji: not null, SkipDates: not null } => leftOut.All(member => member is { AccountId: not null }),
        _ => false,
    };
}
