namespace Hasana.Domain.DailyRoutines;

/// <summary>Who has the Daily routine while it is on.</summary>
public enum DailyRoutineAudience
{
    /// <summary>Everyone but those who are a Guest and nothing more.</summary>
    Everyone,

    /// <summary>The leads, Dispatchers and members of the teams chosen, not of the teams below those.</summary>
    ChosenTeams,
}
