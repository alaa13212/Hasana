using System.Linq.Expressions;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>An Offered form as whoever may send it finds it, with the team that offers it and nothing of its project.</summary>
public sealed record OfferedForm(long Id, string Name, long TeamId, string TeamName)
{
    /// <summary>The Offered form of a Form, as the database reads it.</summary>
    public static readonly Expression<Func<Form, OfferedForm>> FROM_FORM = form => new OfferedForm(form.Id, form.Name, form.Project.TeamId, form.Project.Team.Name) { LinkKey = form.LinkKey };

    /// <summary>What the Form's link names it by.</summary>
    public Guid LinkKey { get; init; }

    /// <summary>Whether the assignment the Form is offered for is refused without a Form of the team.</summary>
    public bool IsRequired { get; init; }

    /// <summary>The Form, offered for an assignment that is refused without one.</summary>
    public OfferedForm AsRequired() => this with { IsRequired = true };
}
