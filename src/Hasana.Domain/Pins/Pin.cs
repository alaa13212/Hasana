using System.Linq.Expressions;
using Hasana.Domain.People;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Pins;

/// <summary>A project, portfolio, team or named view a person keeps in their own menu.</summary>
[Index(nameof(PersonId), nameof(Position))]
[Index(nameof(PersonId), nameof(ProjectId), IsUnique = true)]
[Index(nameof(PersonId), nameof(PortfolioId), IsUnique = true)]
[Index(nameof(PersonId), nameof(TeamId), IsUnique = true)]
[Index(nameof(PersonId), nameof(SavedViewId), IsUnique = true)]
public sealed class Pin : IPositioned
{
    public long Id { get; set; }

    public long PersonId { get; set; }

    /// <summary>Where the Pin stands among the person's, counting from 1.</summary>
    public int Position { get; set; }

    /// <summary>The id of the project; null when the Pin is on no project.</summary>
    public long? ProjectId { get; set; }

    /// <summary>The id of the portfolio; null when the Pin is on no portfolio.</summary>
    public long? PortfolioId { get; set; }

    /// <summary>The id of the team; null when the Pin is on no team.</summary>
    public long? TeamId { get; set; }

    /// <summary>The id of the named view; null when the Pin is on no view.</summary>
    public long? SavedViewId { get; set; }

    public Person Person { get; set; } = null!;

    public Project? Project { get; set; }

    public Portfolio? Portfolio { get; set; }

    public Team? Team { get; set; }

    public SavedView? SavedView { get; set; }

    /// <summary>Whether a row is the Pin of the person with <paramref name="personId" /> on <paramref name="subject" />.</summary>
    public static Expression<Func<Pin, bool>> IsOf(long personId, PinSubject subject)
    {
        long? projectId = subject.ProjectId;
        long? portfolioId = subject.PortfolioId;
        long? teamId = subject.TeamId;
        long? savedViewId = subject.SavedViewId;
        return pin => pin.PersonId == personId && pin.ProjectId == projectId && pin.PortfolioId == portfolioId && pin.TeamId == teamId && pin.SavedViewId == savedViewId;
    }
}
