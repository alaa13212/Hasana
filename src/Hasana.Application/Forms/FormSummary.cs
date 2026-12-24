using System.Linq.Expressions;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>A Form as its project's list shows it.</summary>
public sealed record FormSummary(long Id, string Name, bool IsOpen)
{
    /// <summary>The summary of a Form, as the database reads it.</summary>
    public static readonly Expression<Func<Form, FormSummary>> FROM_FORM = form => new FormSummary(form.Id, form.Name, form.IsOpen);
}
