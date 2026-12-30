using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Rules;

/// <summary>Something a project, a team's Intake or a person's My Tasks does by itself: one trigger and one or more actions in order, which may end in Branches.</summary>
[Index(nameof(ProjectId), nameof(Position))]
[Index(nameof(TeamId), nameof(Position))]
[Index(nameof(PersonId), nameof(Position))]
public sealed class Rule : INamed, IRuleTaskBounds, IWorkRecord, IPositioned
{
    /// <summary>The most Rules one project, Intake or person has.</summary>
    public const int MAX_PER_HOLDER = 50;
    public const int MAX_ACTIONS = 20;

    public long Id { get; set; }

    /// <summary>The id of the project the Rule belongs to; null for any other Rule.</summary>
    public long? ProjectId { get; private init; }

    /// <summary>The id of the team whose Intake the Rule belongs to; null for any other Rule.</summary>
    public long? TeamId { get; private init; }

    /// <summary>The id of the person whose My Tasks the Rule belongs to; null for any other Rule.</summary>
    public long? PersonId { get; private init; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Where the Rule stands among those of its project, Intake or person, counting from 1.</summary>
    public int Position { get; set; }

    public bool IsOn { get; private set; }

    /// <summary>When the Rule began to wait for the days its trigger counts: made, given another trigger or switched on.</summary>
    public DateTimeOffset WaitsSince { get; private set; }

    public RuleTriggerKind TriggerKind { get; private set; }

    public RuleTriggerChoice TriggerChoice { get; private set; }

    /// <summary>The id of the section a move must reach; null for any.</summary>
    public long? TriggerSectionId { get; private set; }

    /// <summary>The status that starts the Rule; null for any.</summary>
    public WorkStatus? TriggerStatus { get; private set; }

    /// <summary>The id of the person a task must be assigned to; null for any.</summary>
    public long? TriggerPersonId { get; private set; }

    /// <summary>The id of the team a task must be assigned to or land in the Intake of; null for any.</summary>
    public long? TriggerTeamId { get; private set; }

    /// <summary>The id of the Template role whose filler a task must be assigned to or land in the Intake of, which nobody filled; null for none.</summary>
    public long? TriggerRoleId { get; private set; }

    /// <summary>The id of the Custom field that must change; null for none.</summary>
    public long? TriggerFieldId { get; private set; }

    /// <summary>The id of the option the field must get; null for any.</summary>
    public long? TriggerOptionId { get; private set; }

    /// <summary>The id of the Tag a task must get or lose; null for any.</summary>
    public long? TriggerTagId { get; private set; }

    /// <summary>The id of the Form that must make a task or be filled in on it; null for any.</summary>
    public long? TriggerFormId { get; private set; }

    /// <summary>The date that must change or that <see cref="TriggerDayOffset" /> is counted from; null for none.</summary>
    public RuleDate? TriggerDate { get; private set; }

    /// <summary>How many days after the date the Rule starts, below zero before it; null for a trigger that waits for no day.</summary>
    public int? TriggerDayOffset { get; private set; }

    /// <summary>What <see cref="TriggerDayOffset" /> counts; null for a trigger that waits for no day.</summary>
    public RuleDayUnit? TriggerDayUnit { get; private set; }

    /// <summary>The filter a task must pass for the Rule to run, written as a page address keeps one; null for none.</summary>
    public string? ConditionsText { get; set; }

    /// <summary>The Branches the actions end in, at every level; null for none.</summary>
    public RuleBranches? Branches { get; set; }

    /// <summary>Whether the Rule runs on subtasks too: those of its project's tasks, and not only the ones added to the project themselves, those that land in its Intake, or those on its person's My Tasks.</summary>
    public bool CanRunOnSubtasks { get; private set; }

    /// <summary>Whether changes made by other Rules start the Rule too.</summary>
    public bool CanBeSetOffByRules { get; set; }

    /// <summary>How many times what the Rule does was saved; switching and moving it do not count.</summary>
    public int Version { get; private set; }

    /// <summary>The id of the person who saved what the Rule does last.</summary>
    public long SavedById { get; private set; }

    public DateTimeOffset SavedAt { get; private set; }

    /// <summary>When the Rule was deleted, which leaves only its name for the histories of what it changed; null while it stands.</summary>
    public DateTimeOffset? RemovedAt { get; private set; }

    /// <summary>How far the Rule worked when it was last looked over, which the leads and Dispatchers of its team or its person were told of.</summary>
    public RuleHealth Health { get; private set; }

    public Project? Project { get; set; }

    public Team? Team { get; set; }

    /// <summary>The person whose My Tasks the Rule belongs to; null for any other Rule.</summary>
    public Person? Person { get; set; }

    public Person SavedBy { get; set; } = null!;

    /// <summary>What the Rule does, by <see cref="RuleEffectBase.Position" />, the actions of its <see cref="Branches" /> included.</summary>
    public List<RuleAction> Actions { get; set; } = new();

    /// <summary>The team each person is assigned in that an action assigns a task to.</summary>
    public List<RuleSeat> Seats { get; set; } = new();

    /// <summary>What the trigger, the conditions and the actions name, each thing once.</summary>
    public List<RuleNaming> Namings { get; set; } = new();

    /// <summary>The Custom fields the conditions of a Rule of an Intake or a person ask for by name, each once; empty for a Rule of a project.</summary>
    public List<RuleFieldNaming> FieldNamings { get; set; } = new();

    /// <summary>What the Rule belongs to.</summary>
    [NotMapped]
    public RuleHolder Holder
    {
        get => new(ProjectId, TeamId, PersonId);
        init => (ProjectId, TeamId, PersonId) = value;
    }

    /// <summary>The id of the team that looks after the Rule of a project or an Intake, read with its project: the one that owns it or whose Intake it is of.</summary>
    public long OwningTeamId => TeamId ?? Project!.TeamId;

    /// <summary>The name of the project the Rule belongs to, or of the team or person whose Intake or My Tasks it is of, read with it.</summary>
    public string HolderName => Team?.Name ?? Person?.Name ?? Project!.Name;

    /// <summary>Whether the Rule, read with its project and person, is switched on and not in a completed project or of a deactivated person.</summary>
    public bool IsRunning => IsOn && Project?.CompletedAt is null && Person?.DeactivatedAt is null;

    /// <summary>What starts the Rule.</summary>
    public RuleTrigger Trigger => new(TriggerKind, TriggerChoice, TriggerSectionId, TriggerStatus)
    {
        PersonId = TriggerPersonId,
        TeamId = TriggerTeamId,
        RoleId = TriggerRoleId,
        FieldId = TriggerFieldId,
        OptionId = TriggerOptionId,
        TagId = TriggerTagId,
        FormId = TriggerFormId,
        Date = TriggerDate,
        Day = TriggerDayOffset is { } offset && TriggerDayUnit is { } unit ? new RuleDay(offset, unit) : null,
    };

    /// <summary>Replaces what starts the Rule, which waits for its days from <paramref name="at" />.</summary>
    public void StartOn(RuleTrigger trigger, DateTimeOffset at)
    {
        (TriggerKind, TriggerChoice, TriggerSectionId, TriggerStatus) = (trigger.Kind, trigger.Choice, trigger.SectionId, trigger.Status);
        (TriggerPersonId, TriggerTeamId, TriggerRoleId, TriggerTagId, TriggerFormId) = (trigger.PersonId, trigger.TeamId, trigger.RoleId, trigger.TagId, trigger.FormId);
        (TriggerFieldId, TriggerOptionId) = (trigger.FieldId, trigger.OptionId);
        (TriggerDate, TriggerDayOffset, TriggerDayUnit) = (trigger.Date, trigger.Day?.Offset, trigger.Day?.Unit);
        WaitsSince = at;
    }

    /// <summary>Sets whether the Rule runs on subtasks too; one that begins to waits for their days from <paramref name="at" />.</summary>
    public void RunOnSubtasks(bool canRun, DateTimeOffset at)
    {
        if (canRun && !CanRunOnSubtasks)
            WaitsSince = at;

        CanRunOnSubtasks = canRun;
    }

    /// <summary>Records that the person with <paramref name="personId" /> saved what the Rule does at <paramref name="at" />.</summary>
    public void MarkSaved(long personId, DateTimeOffset at)
    {
        SavedById = personId;
        SavedAt = at;
        Version++;
    }

    /// <summary>The Branches right within the one at <paramref name="parentPosition" />, or right in the Rule for null, in the order they are tried.</summary>
    public IReadOnlyList<RuleBranch> BranchesIn(int? parentPosition) => Branches?.All.Where(branch => branch.ParentPosition == parentPosition).OrderBy(branch => branch.Position).ToList() ?? [];

    /// <summary>The actions right within the Branch at <paramref name="branchPosition" />, or right in the Rule for null, in order.</summary>
    public IReadOnlyList<RuleAction> ActionsIn(int? branchPosition) => Actions.Where(action => action.BranchPosition == branchPosition).OrderBy(action => action.Position).ToList();

    /// <summary>Switches the Rule on, to wait for its days from <paramref name="at" />.</summary>
    public void SwitchOn(DateTimeOffset at)
    {
        IsOn = true;
        WaitsSince = at;
    }

    public void SwitchOff() => IsOn = false;

    /// <summary>Keeps that the Rule was found as <paramref name="health" /> says; true when that is worse than it was.</summary>
    public bool Find(RuleHealth health)
    {
        bool isWorse = health > Health;
        Health = health;
        return isWorse;
    }

    /// <summary>Keeps that the Rule, read with its <see cref="Namings" />, names <paramref name="things" /> and nothing else, each with whether the trigger or a condition, one of a Branch included, does.</summary>
    public void KeepNamed(IReadOnlyDictionary<(RuleThing Thing, long Id), bool> things)
    {
        Namings.RemoveAll(naming => !things.ContainsKey((naming.Thing, naming.ThingId)));
        foreach (((RuleThing thing, long id), bool isNeededToRun) in things)
        {
            RuleNaming? naming = Namings.Find(item => item.Thing == thing && item.ThingId == id);
            if (naming is null)
                Namings.Add(naming = new RuleNaming { Thing = thing, ThingId = id });

            naming.IsNeededToRun = isNeededToRun;
        }
    }

    /// <summary>
    ///     Keeps that the conditions of the Rule, read with its <see cref="FieldNamings" />, ask by name for <paramref name="fields" /> and no other, each with the ids of the fields called
    ///     so now. One they asked for before keeps the ids it has.
    /// </summary>
    public void KeepFieldsNamed(IReadOnlyDictionary<NamedField, long[]> fields)
    {
        FieldNamings.RemoveAll(naming => !fields.ContainsKey(naming.Field));
        FieldNamings.AddRange(fields.ExceptBy(FieldNamings.Select(naming => naming.Field), field => field.Key)
            .Select(field => new RuleFieldNaming { Name = field.Key.Name, Kind = field.Key.Kind, FieldIds = field.Value }));
    }

    /// <summary>Keeps which of the <see cref="Namings" /> the Rule was found to miss; true when others are missing than before, or for another reason.</summary>
    public bool KeepMissing(RuleFindings found)
    {
        bool isChanged = false;
        foreach (RuleNaming naming in Namings)
        {
            RuleFaultReason? fault = found.Missing.TryGetValue((naming.Thing, naming.ThingId), out RuleFaultReason reason) ? reason : null;
            isChanged |= fault != naming.Fault;
            naming.Fault = fault;
        }

        return isChanged;
    }

    /// <summary>A Rule called <paramref name="name" /> that does what this one does, switched off, with no place among the others yet and without its <see cref="FieldNamings" />.</summary>
    public Rule Copy(string name, DateTimeOffset at)
    {
        Rule copy = new() { Holder = Holder, Name = name, ConditionsText = ConditionsText, Branches = Branches, CanBeSetOffByRules = CanBeSetOffByRules, Health = Health };
        copy.StartOn(Trigger, at);
        copy.RunOnSubtasks(CanRunOnSubtasks, at);
        copy.Actions = Actions.OrderBy(action => action.Position).Select(action => RuleAction.Of(action.Effect, action.BranchPosition)).ToList();
        copy.Seats = Seats.Select(seat => new RuleSeat { PersonId = seat.PersonId, TeamId = seat.TeamId }).ToList();
        copy.Namings = Namings.Select(naming => new RuleNaming { Thing = naming.Thing, ThingId = naming.ThingId, IsNeededToRun = naming.IsNeededToRun, Fault = naming.Fault }).ToList();
        PositionedList.Number(copy.Actions);
        return copy;
    }

    /// <summary>Deletes the Rule for good, keeping its name.</summary>
    public void Remove(DateTimeOffset at)
    {
        RemovedAt = at;
        IsOn = false;
        ConditionsText = null;
        Branches = null;
        Actions.Clear();
        Seats.Clear();
        Namings.Clear();
        FieldNamings.Clear();
    }
}
