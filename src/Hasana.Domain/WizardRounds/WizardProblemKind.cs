namespace Hasana.Domain.WizardRounds;

/// <summary>Why a file is not a Wizard round.</summary>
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

    /// <summary>A ranking has fewer or more options than the format allows.</summary>
    WrongRanking,

    /// <summary>A bracket has fewer or more options than the format allows.</summary>
    WrongBracket,

    /// <summary>A piece of evidence is of a kind nobody knows, has a source but no words, is a table too large to show or whose rows do not fit its columns, or is a picture that cannot show; or a question has too many pieces.</summary>
    WrongEvidence,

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

    /// <summary>A question or row recommends an answer it does not offer, a ranking an order without each option once, or a question with rows an answer itself.</summary>
    WrongRecommendation,

    /// <summary>The file is over the size read for the wizard.</summary>
    TooLarge,

    /// <summary>A part is not of the kind the format asks for.</summary>
    WrongPart,

    /// <summary>It is not JSON, or its parts are nested too deep.</summary>
    NotJson,

    /// <summary>It is JSON with nothing of a round about it, or answers to one.</summary>
    NotRound,
}
