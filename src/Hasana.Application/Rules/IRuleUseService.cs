using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Rules;

/// <summary>Tells which Rules use a thing before it is removed.</summary>
[RemoteService]
public interface IRuleUseService
{
    /// <summary>
    ///     The Rules that stop or skip an action once the sections, Custom fields, Tags, projects, tasks or people asked about are gone, a project with its Forms, without those that go along with them. Refuses whoever may
    ///     not remove them, as removing them does; tasks the caller may not read are left out. Projects are asked about one at a
    ///     time; more refuse with <see cref="Refusal.TooManySelected" />. An option refuses with <see cref="Refusal.UnknownOption" /> and a team with <see cref="Refusal.UnknownTeam" />.
    /// </summary>
    Task<RulesInUse> FindRulesUsingAsync(RuleUseQuery query, CancellationToken cancellationToken);
}
