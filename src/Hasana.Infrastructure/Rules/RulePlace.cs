using Hasana.Application.Rules;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.Rules;

/// <summary>The project or the team whose Rules the caller reads, or the caller for their own, one of the three, and whether they may change them.</summary>
internal sealed record RulePlace(Project? Project, Team? Team, Person? Person, bool CanChange)
{
    /// <summary>The Rules of the place, as <paramref name="readout" /> has them.</summary>
    public ProjectRules ToRules(ProjectRulesReadout readout) => this switch
    {
        { Team: { } team } => ProjectRules.From(team, readout),
        { Person: { } person } => ProjectRules.From(person, readout),
        _ => ProjectRules.From(Project!, readout),
    };
}
