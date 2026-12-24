namespace Hasana.Domain.WizardRounds;

/// <summary>Why a file that looks like a Wizard round is not one.</summary>
public enum WizardProblemKind
{
    /// <summary>It is on a comment, a round of a review or anything else but the task itself.</summary>
    NotOnTask,

    /// <summary>It holds several rounds.</summary>
    Backup,

    Brainstorm,

    /// <summary>It is a list of questions with nothing around it.</summary>
    BareList,

    MissingTitle,

    /// <summary>The version of the wizard it needs is not written as one.</summary>
    WrongVersion,

    NoQuestions,

    /// <summary>A question or row has no id, section or title, or its id is over the limit.</summary>
    MissingWords,

    RepeatedId,

    /// <summary>A question is of a type nobody knows.</summary>
    UnknownType,

    Ranking,

    Bracket,

    Evidence,

    Popup,

    MissingOptions,

    RepeatedOption,

    /// <summary>A question has more options with a description than the format allows.</summary>
    TooManyCards,

    /// <summary>The lowest, highest or step of a number question is missing or impossible.</summary>
    WrongRange,

    /// <summary>A question with rows has none, or has options with a description.</summary>
    WrongRows,

    /// <summary>A follow-up is on another kind of question than one with options, has follow-ups of its own, or waits for an option its question has not.</summary>
    WrongFollowUp,

    /// <summary>A question or row recommends an answer it does not offer, or a question with rows recommends one itself.</summary>
    WrongRecommendation,

    /// <summary>The file is over the size read for the wizard.</summary>
    TooLarge,

    /// <summary>A part is not of the kind the format asks for.</summary>
    WrongPart,
}
