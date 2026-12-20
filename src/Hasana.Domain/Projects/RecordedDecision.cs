using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Calendar;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A decision made outside Hasana that someone recorded on a project, with the tasks it is about.</summary>
[Index(nameof(ProjectId), nameof(ListedAt))]
public sealed class RecordedDecision : IWorkRecord, ISearchable, ISupersedable
{
    public long Id { get; set; }

    public long ProjectId { get; set; }

    /// <summary>What was decided, in one line.</summary>
    [StringLength(DisplayName.MAX_LENGTH)] public string What { get; set; } = string.Empty;

    /// <summary>Why, as stored: Rich text whose mentions name their items by id.</summary>
    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string Why { get; set; } = string.Empty;

    public DateOnly DecidedOn { get; set; }

    /// <summary>The moment the decision takes in the newest-first order of a project's Decisions.</summary>
    public DateTimeOffset ListedAt { get; set; }

    public DateTimeOffset RecordedAt { get; set; }

    /// <summary>When it was withdrawn; null while it stands.</summary>
    public DateTimeOffset? WithdrawnAt { get; set; }

    /// <summary>Who withdrew it; null while it stands.</summary>
    public long? WithdrawnById { get; set; }

    /// <summary>The folded text of what and why that search looks in.</summary>
    public string SearchText { get; set; } = string.Empty;

    /// <summary>The folded text of what alone.</summary>
    public string WhatSearchText { get; set; } = string.Empty;

    public Project Project { get; set; } = null!;

    public Person? WithdrawnBy { get; set; }

    public List<RecordedDecisionDecider> Deciders { get; set; } = new();

    public List<RecordedDecisionTask> Tasks { get; set; } = new();

    /// <summary>Every change made to it, the recording first.</summary>
    public List<RecordedDecisionChange> Changes { get; set; } = new();

    /// <summary>The earlier decisions it supersedes, while it is not withdrawn.</summary>
    public List<SupersededDecision> Supersedes { get; set; } = new();

    /// <summary>The newer Recorded decisions that supersede it; it is superseded while one of them is not withdrawn.</summary>
    public List<SupersededDecision> SupersededBy { get; set; } = new();

    public bool IsWithdrawn => WithdrawnAt is not null;

    /// <summary>
    ///     Sets the date decided and, from it, <see cref="ListedAt" />: now for a decision taken today in <paramref name="calendar" />, else the
    ///     last moment of its day there.
    /// </summary>
    public void DecideOn(DateOnly decidedOn, WorkingCalendar calendar)
    {
        DecidedOn = decidedOn;
        ListedAt = decidedOn == calendar.Today ? calendar.Now : calendar.StartOf(decidedOn.AddDays(1)).AddTicks(-1);
    }

    /// <summary>Folds what and why into <see cref="SearchText" /> and what into <see cref="WhatSearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown)
    {
        SearchText = SearchFolding.Index(What, markdown.TextOf(Why));
        WhatSearchText = SearchFolding.Index(What);
    }
}
