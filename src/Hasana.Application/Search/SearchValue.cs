namespace Hasana.Application.Search;

/// <summary>The words of a value typed after an operator that no field, period, kind or other list of choices names.</summary>
public enum SearchValue
{
    /// <summary>Tasks still open.</summary>
    Open,

    /// <summary>Tasks that are done.</summary>
    Done,

    /// <summary>Projects not completed.</summary>
    OpenProject,

    /// <summary>Projects with no Status update yet.</summary>
    NoStatus,

    /// <summary>The reader.</summary>
    Me,

    /// <summary>Every team of the reader.</summary>
    MyTeams,
}
