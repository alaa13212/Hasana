using System.Linq.Expressions;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>A Form as its project's list shows it, and whether a question is linked to a field off the project's list.</summary>
public sealed record FormSummary(long Id, string Name, bool IsOpen, bool HasMissingField = false)
{
    /// <summary>The summary of a Form, as the database reads it.</summary>
    public static readonly Expression<Func<Form, FormSummary>> FROM_FORM = form => new FormSummary(form.Id, form.Name, form.IsOpen,
        form.Questions.Any(question => question.Fills == FormAnswerPlace.CustomField && (question.CustomField == null || question.CustomField.IsOffList)))
    {
        IntakeTeamName = form.IsAssigningNobody ? null : form.IntakeTeam == null ? form.Project.Team.Name : form.IntakeTeam.Name,
        IsOffered = form.IsOffered,
    };

    /// <summary>The name of the team whose Intake the Form sends to; null when it assigns nobody.</summary>
    public string? IntakeTeamName { get; init; }

    /// <summary>Whether its team offers the Form while it is open.</summary>
    public bool IsOffered { get; init; }
}
