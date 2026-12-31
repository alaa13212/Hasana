using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Rules;

/// <summary>What starts a <see cref="Rule" />. The section, person, team, field, option, Tag or Form it names may have been removed since.</summary>
/// <param name="SectionId">The id of the section a move must reach.</param>
/// <param name="Status">The status the task must get.</param>
public readonly record struct RuleTrigger(RuleTriggerKind Kind, RuleTriggerChoice Choice, long? SectionId, WorkStatus? Status)
{
    /// <summary>What can happen to the value of a field or date, every one of them first.</summary>
    public static readonly IReadOnlyList<RuleTriggerChoice> CHANGES = [RuleTriggerChoice.Any, RuleTriggerChoice.Set, RuleTriggerChoice.Changed, RuleTriggerChoice.Cleared];

    /// <summary>The id of the person the task must be assigned to.</summary>
    public long? PersonId { get; init; }

    /// <summary>The id of the team the task must be assigned to, or in whose Intake it must land.</summary>
    public long? TeamId { get; init; }

    /// <summary>The id of the Template role whose filler the task must be assigned to, or in whose Intake it must land.</summary>
    public long? RoleId { get; init; }

    /// <summary>The id of the Custom field whose value must change.</summary>
    public long? FieldId { get; init; }

    /// <summary>The id of the option the field must get.</summary>
    public long? OptionId { get; init; }

    /// <summary>The id of the Tag the task must get or lose.</summary>
    public long? TagId { get; init; }

    /// <summary>The id of the Form that must make the task or be filled in on it.</summary>
    public long? FormId { get; init; }

    /// <summary>The date that must change, or that <see cref="Day" /> is counted from.</summary>
    public RuleDate? Date { get; init; }

    /// <summary>The day the Rule starts on.</summary>
    public RuleDay? Day { get; init; }

    /// <summary>Whether the trigger names what its choice needs and nothing else.</summary>
    public bool IsComplete => NeededParts() is { } needed && needed == NamedParts() && HasKnownValues;

    private bool IsForPerson => Kind == RuleTriggerKind.AssignedToPerson;

    private bool HasKnownValues =>
        (Status is not { } status || Enum.IsDefined(status)) && (Date is not { } date || Enum.IsDefined(date)) && (Day is not { } day || day.IsValid);

    /// <summary>Whether <paramref name="happening" />, in the Rule's project or to a task it is about, starts the Rule.</summary>
    public bool IsMetBy(TaskHappening happening) =>
        happening.Kind == Kind && IsComplete && IsNamed(happening) && Choice switch
        {
            RuleTriggerChoice.Any or RuleTriggerChoice.Chosen => true,
            RuleTriggerChoice.AnyCompleted => happening.Status is { } status && status.IsClosed(),
            RuleTriggerChoice.Set or RuleTriggerChoice.Changed or RuleTriggerChoice.Cleared => happening.Change == Choice,
            RuleTriggerChoice.Assigned or RuleTriggerChoice.ByForm or RuleTriggerChoice.Forwarded or RuleTriggerChoice.HandedOff or RuleTriggerChoice.Returned or RuleTriggerChoice.Asked =>
                happening.Change == Choice,
            _ => throw new InvalidOperationException($"No rule trigger choice {Choice}."),
        };

    /// <summary>Whether everything the trigger names is what <paramref name="happening" /> was about.</summary>
    private bool IsNamed(TaskHappening happening) =>
        (SectionId is null || SectionId == happening.SectionId)
        && (Status is null || Status == happening.Status)
        && (PersonId is null || PersonId == happening.PersonId)
        && (TeamId is null || TeamId == happening.TeamId)
        && RoleId is null
        && (FieldId is null || FieldId == happening.FieldId)
        && (OptionId is null || OptionId == happening.OptionId)
        && (TagId is null || TagId == happening.TagId)
        && (FormId is null || FormId == happening.FormId)
        && (Date is null || Date == happening.Date);

    /// <summary>What the kind and choice need named; null for a choice the kind does not have.</summary>
    private TriggerParts? NeededParts() => (Kind, Choice) switch
    {
        (RuleTriggerKind.AddedToProject, RuleTriggerChoice.Any) => TriggerParts.None,
        (RuleTriggerKind.MovedToSection, RuleTriggerChoice.Any) => TriggerParts.None,
        (RuleTriggerKind.MovedToSection, RuleTriggerChoice.Chosen) => TriggerParts.Section,
        (RuleTriggerKind.StatusSet, RuleTriggerChoice.Any or RuleTriggerChoice.AnyCompleted) => TriggerParts.None,
        (RuleTriggerKind.StatusSet, RuleTriggerChoice.Chosen) => TriggerParts.Status,
        (RuleTriggerKind.AssignedToPerson, RuleTriggerChoice.Any) => TriggerParts.None,
        (RuleTriggerKind.AssignedToPerson, RuleTriggerChoice.Chosen) => TriggerParts.Person,
        (RuleTriggerKind.AssignedToTeam or RuleTriggerKind.LandedInIntake, RuleTriggerChoice.Any) => TriggerParts.None,
        (RuleTriggerKind.AssignedToTeam or RuleTriggerKind.LandedInIntake, RuleTriggerChoice.Chosen) => TriggerParts.Team,
        (RuleTriggerKind.LandedInIntake, _) when RuleHolder.LANDINGS.Contains(Choice) => TriggerParts.None,
        (RuleTriggerKind.TriageTargetPassed, RuleTriggerChoice.Any) => TriggerParts.None,
        (RuleTriggerKind.FieldChanged, RuleTriggerChoice.Chosen) => TriggerParts.Field | TriggerParts.Option,
        (RuleTriggerKind.FieldChanged, _) when CHANGES.Contains(Choice) => TriggerParts.Field,
        (RuleTriggerKind.TagAdded or RuleTriggerKind.TagRemoved, RuleTriggerChoice.Any) => TriggerParts.None,
        (RuleTriggerKind.TagAdded or RuleTriggerKind.TagRemoved, RuleTriggerChoice.Chosen) => TriggerParts.Tag,
        (RuleTriggerKind.FormFilledIn, RuleTriggerChoice.Any) => TriggerParts.None,
        (RuleTriggerKind.FormFilledIn, RuleTriggerChoice.Chosen) => TriggerParts.Form,
        (RuleTriggerKind.DateChanged, _) when CHANGES.Contains(Choice) => TriggerParts.Date,
        (RuleTriggerKind.DateComing, RuleTriggerChoice.Any) => TriggerParts.Date | TriggerParts.Day,
        (RuleTriggerKind.NewlyMine, RuleTriggerChoice.Any or RuleTriggerChoice.Assigned or RuleTriggerChoice.Asked) => TriggerParts.None,
        (RuleTriggerKind.BackToMe or RuleTriggerKind.ExpectedDelivered, RuleTriggerChoice.Any) => TriggerParts.None,
        _ => null,
    };

    private TriggerParts NamedParts() =>
        PartIf(SectionId is not null, TriggerParts.Section)
        | PartIf(Status is not null, TriggerParts.Status)
        | PartIf(IsNamedOnce(PersonId, IsForPerson ? RoleId : null), TriggerParts.Person)
        | PartIf(IsNamedOnce(TeamId, IsForPerson ? null : RoleId), TriggerParts.Team)
        | PartIf(FieldId is not null, TriggerParts.Field)
        | PartIf(OptionId is not null, TriggerParts.Option)
        | PartIf(TagId is not null, TriggerParts.Tag)
        | PartIf(FormId is not null, TriggerParts.Form)
        | PartIf(Date is not null, TriggerParts.Date)
        | PartIf(Day is not null, TriggerParts.Day);

    /// <summary>Whether either somebody or the Template role in their place is named, and not both.</summary>
    private static bool IsNamedOnce(long? id, long? roleId) => id is null != roleId is null;

    private static TriggerParts PartIf(bool isNamed, TriggerParts part) => isNamed ? part : TriggerParts.None;

    /// <summary>The things a trigger may name.</summary>
    [Flags]
    private enum TriggerParts
    {
        None = 0,
        Section = 1,
        Status = 2,
        Person = 4,
        Team = 8,
        Field = 16,
        Option = 32,
        Tag = 64,
        Date = 128,
        Day = 256,
        Form = 512,
    }
}
