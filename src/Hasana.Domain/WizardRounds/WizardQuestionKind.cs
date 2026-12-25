namespace Hasana.Domain.WizardRounds;

/// <summary>How a question of a Wizard round is answered.</summary>
public enum WizardQuestionKind
{
    /// <summary>By one of its options.</summary>
    Choice,

    Number,

    /// <summary>By one option for each of its rows.</summary>
    Table,

    /// <summary>By putting its options in order, best first.</summary>
    Ranking,

    /// <summary>By picking the better of two options until one is left.</summary>
    Bracket,
}
