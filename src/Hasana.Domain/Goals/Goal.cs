using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Comments;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Goals;

/// <summary>A result aimed for in a period, belonging to one team, or to none as an Organisation goal.</summary>
[Index(nameof(TeamId))]
[Index(nameof(OwnerId))]
public sealed class Goal : INamed, IDescribed
{
    public long Id { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Who may read the goal.</summary>
    public ItemVisibility Visibility { get; set; }

    /// <summary>The id of the team the goal belongs to; null for an Organisation goal.</summary>
    public long? TeamId { get; set; }

    /// <summary>The id of the Goal owner; null for none.</summary>
    public long? OwnerId { get; set; }

    /// <summary>The Goal period.</summary>
    public GoalPeriod Period { get; set; } = null!;

    /// <summary>The goal's description as stored: Rich text whose mentions name their items by id.</summary>
    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string Description { get; private set; } = string.Empty;

    /// <summary>How many times the description was written.</summary>
    public int DescriptionVersion { get; private set; }

    /// <summary>The last save of the description that an editor numbered.</summary>
    public SaveTurn DescriptionTurn { get; set; } = new();

    /// <summary>How the goal is measured.</summary>
    public GoalMeasure Measure { get; private set; } = GoalMeasure.NONE;

    /// <summary>The number of the goal's progress line, one more for each change of the way it is measured or of the unit.</summary>
    public int Line { get; private set; }

    /// <summary>When the progress line began, at the starting value.</summary>
    public DateTimeOffset LineStartedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Team? Team { get; set; }

    [DeleteBehavior(DeleteBehavior.Restrict)] public Person? Owner { get; set; }

    /// <summary>The people added to the goal, who may read it.</summary>
    public List<GoalMember> Members { get; set; } = new();

    /// <summary>Replaces the description.</summary>
    public void Describe(StoredText description)
    {
        Description = description.Value;
        DescriptionVersion++;
    }

    /// <summary>Measures the goal by <paramref name="measure" /> from <paramref name="at" /> on, beginning a new line when the way or the unit is another.</summary>
    public void MeasureBy(GoalMeasure measure, DateTimeOffset at)
    {
        if (!measure.CountsAs(Measure))
        {
            Line++;
            LineStartedAt = at;
        }

        Measure = measure;
    }
}
