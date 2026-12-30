using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Rules;

/// <summary>Tells which Rules and Forms use a thing before it is removed.</summary>
[RemoteService]
public interface IRuleUseService
{
    /// <summary>
    ///     The Rules that stop or skip an action once the sections, Custom fields, Tags, projects, tasks, people, teams or Forms asked about are gone, a project with its Forms, without those that go along with them, and the Forms of the project that use a section, Custom field or Tag of it. Refuses whoever may
    ///     not remove them, as removing them does; tasks the caller may not read are left out. Projects and Forms are asked about one at a
    ///     time; more refuse with <see cref="Refusal.TooManySelected" />. An option refuses with <see cref="Refusal.UnknownOption" />.
    /// </summary>
    Task<RulesAndFormsInUse> FindRulesAndFormsUsingAsync(RuleUseQuery query, CancellationToken cancellationToken);
}
