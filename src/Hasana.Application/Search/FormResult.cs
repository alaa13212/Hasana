using System.Linq.Expressions;
using Hasana.Domain.Forms;

namespace Hasana.Application.Search;

/// <summary>An open Form a search found, with the team that owns its project and nothing of the project itself.</summary>
/// <param name="LinkKey">What the Form's link names it by.</param>
public sealed record FormResult(long Id, string Name, string TeamName, Guid LinkKey)
{
    /// <summary>The result for a Form, as the database reads it.</summary>
    public static readonly Expression<Func<Form, FormResult>> FROM_FORM = form => new FormResult(form.Id, form.Name, form.Project.Team.Name, form.LinkKey);
}
