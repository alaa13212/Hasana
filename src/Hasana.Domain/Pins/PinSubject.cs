namespace Hasana.Domain.Pins;

/// <summary>A project, portfolio, team or named view that a person can pin.</summary>
public readonly record struct PinSubject(PinKind Kind, long Id)
{
    /// <summary>The id of the project; null when the subject is no project.</summary>
    public long? ProjectId => Kind == PinKind.Project ? Id : null;

    /// <summary>The id of the portfolio; null when the subject is no portfolio.</summary>
    public long? PortfolioId => Kind == PinKind.Portfolio ? Id : null;

    /// <summary>The id of the team; null when the subject is no team.</summary>
    public long? TeamId => Kind == PinKind.Team ? Id : null;

    /// <summary>The id of the named view; null when the subject is no view.</summary>
    public long? SavedViewId => Kind == PinKind.SavedView ? Id : null;
}
