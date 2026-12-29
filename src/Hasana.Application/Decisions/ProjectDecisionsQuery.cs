using System.ComponentModel;
using Hasana.Application.Agents.Tools;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Validation;

namespace Hasana.Application.Decisions;

/// <summary>Which of a project's Decisions to list.</summary>
public sealed class ProjectDecisionsQuery
{
    /// <summary>How many Decisions one page of the list holds.</summary>
    public const int PAGE_SIZE = 50;

    /// <summary>The most pages one read lists.</summary>
    public const int MAX_PAGES = 200;

    [Description("The project whose Decisions to list.")]
    [Needed]
    public long ProjectId { get; set; }

    /// <summary>Words the question, context, decision or decider's comment, a Recorded decision's what or why, or else the name of a task <see cref="Source" /> looks at, must have; empty for any.</summary>
    [MaxTextLength(Refusal.SearchTooLong, SearchForm.MAX_TEXT_LENGTH)]
    [Description("Words the question, answer, what or why must have.")]
    public string Text { get; set; } = string.Empty;

    /// <summary>The ids of the people who decided, any of them; empty for anyone.</summary>
    [Description("Only those any of these people decided.")]
    public IReadOnlyList<long> DeciderIds { get; set; } = [];

    /// <summary>Where the Decisions came from; null for anywhere.</summary>
    [DefinedValue(Refusal.UnknownDecisionOrigin)]
    [Description("Only those asked on a task (Request), or only those recorded (Recorded).")]
    public DecisionOrigin? Origin { get; set; }

    /// <summary>Words the name of the source task, or of a task a Recorded decision links, must have; empty for any.</summary>
    [MaxTextLength(Refusal.SearchTooLong, SearchForm.MAX_TEXT_LENGTH)]
    [Description("Words the name of the Decision's task must have.")]
    public string Source { get; set; } = string.Empty;

    /// <summary>How many pages to list, from the newest.</summary>
    [Description("How many pages of 50, from the newest.")]
    public int Pages { get; set; } = 1;

    /// <summary>How many pages of withdrawn Recorded decisions to list, from the last withdrawn.</summary>
    [Description("How many pages of withdrawn ones.")]
    public int WithdrawnPages { get; set; } = 1;

    /// <summary>How many pages of superseded Decisions to list, from the newest.</summary>
    [Description("How many pages of superseded ones.")]
    public int SupersededPages { get; set; } = 1;
}
