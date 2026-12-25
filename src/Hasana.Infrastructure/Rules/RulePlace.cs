using Hasana.Application.Rules;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;

namespace Hasana.Infrastructure.Rules;

/// <summary>The project or the team whose Rules the caller reads, one of the two, and whether they may change them.</summary>
internal sealed record RulePlace(Project? Project, Team? Team, bool CanChange)
{
    /// <summary>The Rules of the place, as <paramref name="readout" /> has them.</summary>
    public ProjectRules ToRules(ProjectRulesReadout readout) => Team is { } team ? ProjectRules.From(team, readout) : ProjectRules.From(Project!, readout);
}
