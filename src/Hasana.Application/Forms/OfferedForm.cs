using System.Linq.Expressions;
using Hasana.Domain.Forms;
using Hasana.Domain.Search;

namespace Hasana.Application.Forms;

/// <summary>An Offered form as whoever may send it finds it, with the team that offers it and nothing of its project.</summary>
public sealed record OfferedForm(long Id, string Name, long TeamId, string TeamName)
{
    /// <summary>The most characters of an introduction a list tells.</summary>
    private const int MAX_INTRODUCTION_LENGTH = 240;

    /// <summary>The Offered form of a Form, as the database reads it.</summary>
    public static readonly Expression<Func<Form, OfferedForm>> FROM_FORM = form => new OfferedForm(form.Id, form.Name, form.Project.TeamId, form.Project.Team.Name) { LinkKey = form.LinkKey, Introduction = form.Introduction };

    /// <summary>What the Form's link names it by.</summary>
    public Guid LinkKey { get; init; }

    /// <summary>What the Form says before its questions, as far as a list tells it; empty for nothing.</summary>
    public string Introduction { get; init; } = string.Empty;

    /// <summary>Whether the assignment the Form is offered for is refused without a Form of the team.</summary>
    public bool IsRequired { get; init; }

    /// <summary>The Form with what <paramref name="markdown" /> reads in its introduction, cut to what a list tells.</summary>
    public OfferedForm Told(IMarkdownText markdown)
    {
        string text = markdown.TextOf(Introduction).Trim();
        return this with { Introduction = text.Length > MAX_INTRODUCTION_LENGTH ? text[..MAX_INTRODUCTION_LENGTH].TrimEnd() + "…" : text };
    }

    /// <summary>The Form, offered for an assignment that is refused without one.</summary>
    public OfferedForm AsRequired() => this with { IsRequired = true, Introduction = string.Empty };
}
