using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Domain.Rules;

/// <summary>What an action does, at its place in a Rule.</summary>
public abstract class RuleEffectBase
{
    /// <summary>Where the action stands in its Rule, counting from 1.</summary>
    public int Position { get; set; }

    public RuleActionKind Kind { get; private set; }

    /// <summary>The id of the section to move to; null for another kind, and once that section was removed.</summary>
    public long? SectionId { get; private set; }

    /// <summary>The status to set; null for another kind.</summary>
    public WorkStatus? Status { get; private set; }

    /// <summary>The id of the person to assign to; null for another kind, for a team, and once that person was removed.</summary>
    public long? PersonId { get; private set; }

    /// <summary>The id of the team whose Intake to send to; null for another kind, for a person, and once that team was removed.</summary>
    public long? TeamId { get; private set; }

    /// <summary>The comment to add, as Markdown; null for another kind.</summary>
    [StringLength(RuleEffect.MAX_COMMENT_LENGTH)]
    public string? Comment { get; private set; }

    /// <summary>The ids of the people who are to follow; empty for another kind.</summary>
    public long[] FollowerIds { get; private set; } = [];

    /// <summary>Whom a comment mentions, or who is to follow, by what they are to the task.</summary>
    public RuleRoles Roles { get; private set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Global -- Entity Framework sets it.
    public Section? Section { get; set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Global -- Entity Framework sets it.
    public Person? Person { get; set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Global -- Entity Framework sets it.
    public Team? Team { get; set; }

    /// <summary>What the action does.</summary>
    [NotMapped]
    public RuleEffect Effect
    {
        get => new(Kind, SectionId, Status) { PersonId = PersonId, TeamId = TeamId, Comment = Comment, People = RulePeople.Of(FollowerIds), Roles = Roles };
        protected init
        {
            (Kind, SectionId, Status) = (value.Kind, value.SectionId, value.Status);
            (PersonId, TeamId, Comment) = (value.PersonId, value.TeamId, value.Comment);
            (FollowerIds, Roles) = (value.People?.Ids.ToArray() ?? [], value.Roles);
        }
    }
}
