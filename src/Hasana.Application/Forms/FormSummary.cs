using System.Linq.Expressions;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>A Form as its project's list shows it, and whether a question is linked to a field off the project's list.</summary>
public sealed record FormSummary(long Id, string Name, bool IsOpen, bool HasMissingField = false)
{
    /// <summary>The summary of a Form, as the database reads it.</summary>
    public static readonly Expression<Func<Form, FormSummary>> FROM_FORM = form => new FormSummary(form.Id, form.Name, form.IsOpen,
        form.Questions.Any(question => question.Fills == FormAnswerPlace.CustomField && (question.CustomField == null || question.CustomField.IsOffList)));
}
