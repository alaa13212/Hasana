using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.Search;

namespace Hasana.Domain.Teams;

/// <summary>A team in the workspace's single-parent team tree.</summary>
public sealed class Team : INamed, ISearchable
{
    public const int DEFAULT_TRIAGE_TARGET_WORKING_DAYS = 2;

    public long Id { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The id of the team this one sits under; null at the top of the tree.</summary>
    public long? ParentId { get; set; }

    /// <summary>Whether only the team's lead and Dispatchers assign its tasks, not every member.</summary>
    public bool IsLeadOnly { get; set; }

    /// <summary>Whether the team's members may claim tasks from its Intake.</summary>
    public bool IsClaimingAllowed { get; set; }

    /// <summary>How many working days an Intake item may wait before it passes the team's triage target.</summary>
    public int TriageTargetWorkingDays { get; set; } = DEFAULT_TRIAGE_TARGET_WORKING_DAYS;

    /// <summary>Whether outsiders and Agents assign the team a task only by filling in one of its Offered forms, while it has one that takes answers.</summary>
    public bool IsFormRequired { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When an admin retired the team, which has no more work since; null while it is in use.</summary>
    public DateTimeOffset? RetiredAt { get; set; }

    /// <summary>The folded text of the row that search looks in.</summary>
    public string SearchText { get; set; } = string.Empty;

    public Team? Parent { get; set; }

    public bool IsRetired => RetiredAt is not null;

    public TeamNode ToNode() => new(Id, ParentId);

    /// <summary>Folds the name into <see cref="SearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown) => SearchText = SearchFolding.Index(Name);
}
