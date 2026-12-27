using System.Linq.Expressions;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>A Form as its project's list shows it, and whether a question is linked to a field off the project's list.</summary>
public sealed record FormSummary(long Id, string Name, FormAudience Audience, bool HasMissingField = false)
{
    /// <summary>The summary of a Form, as the database reads it.</summary>
    public static readonly Expression<Func<Form, FormSummary>> FROM_FORM = form => new FormSummary(form.Id, form.Name, form.Audience,
        form.Questions.Any(question => question.Fills == FormAnswerPlace.CustomField && (question.CustomField == null || question.CustomField.IsOffList)))
    {
        IntakeTeamName = form.IsAssigningNobody || (form.IntakeTeam != null && form.IntakeTeam.RetiredAt != null) ? null : form.IntakeTeam == null ? form.Project.Team.Name : form.IntakeTeam.Name,
        IsOffered = form.IsOffered,
        LinkKey = form.LinkKey,
    };

    /// <summary>What the Form's link names it by.</summary>
    public Guid LinkKey { get; init; }

    /// <summary>Whether anybody may send it.</summary>
    public bool IsOpen => Audience != FormAudience.Nobody;

    /// <summary>The name of the team whose Intake the Form sends to; null when it assigns nobody.</summary>
    public string? IntakeTeamName { get; init; }

    /// <summary>Whether its team offers the Form while it is open.</summary>
    public bool IsOffered { get; init; }

    /// <summary>The summary once <paramref name="audience" /> may send the Form.</summary>
    public FormSummary OpenTo(FormAudience audience) => this with { Audience = audience };

    /// <summary>A copy named <paramref name="name" />, open to nobody, before the server answers.</summary>
    public FormSummary CopyAs(long id, string name) => this with { Id = id, Name = name, Audience = FormAudience.Nobody, IsOffered = false };
}
