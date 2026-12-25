namespace Hasana.Server.Client.Components;

/// <summary>Whom a Rule assigns a task to, by id: a person, a team or whoever fills a Template role; all null for nobody or not chosen yet.</summary>
public readonly record struct RuleAssigneePick(long? PersonId = null, long? TeamId = null, long? RoleId = null);
