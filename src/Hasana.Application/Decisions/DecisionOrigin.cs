namespace Hasana.Application.Decisions;

/// <summary>Where a Decision of a project came from.</summary>
public enum DecisionOrigin
{
    /// <summary>A Decision request on a task was decided.</summary>
    Request,

    /// <summary>Someone recorded it.</summary>
    Recorded,
}
