namespace Hasana.Domain.Organisations;

/// <summary>What the change list records of a change of who has the Daily routine, with the names of the teams chosen before or after, deleted ones included, by their ids.</summary>
public readonly record struct RecordedRoutinePeopleChange(OrganisationSettingValues From, OrganisationSettingValues To, IReadOnlyDictionary<long, string> TeamNames);
