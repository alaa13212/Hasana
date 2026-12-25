namespace Hasana.Domain.WizardRounds;

/// <summary>The names the Decision Wizard's files use.</summary>
internal static class WizardFormat
{
    public const string TOOL = "decision-wizard";

    /// <summary>The version of the wizard whose answers files Hasana writes.</summary>
    public const string VERSION = "1.1.3";

    public const string BACKUP = "backup";

    public const string BRAINSTORM = "brainstorm";

    /// <summary>The name of the flag, Hasana's own, of an answer that the person's Agent gave.</summary>
    public const string BY_AGENT = "answered_by_agent";

    /// <summary>The name of the flag, Hasana's own, of a file that the person's Agent finished.</summary>
    public const string FINISHED_BY_AGENT = "finished_by_agent";

    public const string TYPE_TABLE = "batch";

    public const string TYPE_NUMBER = "number";

    public const string TYPE_RANKING = "rank";

    public const string TYPE_BRACKET = "bracket";

    /// <summary>The most options a bracket has.</summary>
    public const int MAX_BRACKET = 32;

    /// <summary>The most rounds a bracket has.</summary>
    public const int MAX_ROUNDS = 5;

    public const string EVIDENCE_TEXT = "text";

    public const string EVIDENCE_QUOTE = "quote";

    public const string EVIDENCE_NOTE = "note";

    public const string EVIDENCE_CODE = "code";

    public const string EVIDENCE_STAKE = "stake";

    public const string EVIDENCE_TABLE = "table";

    public const string EVIDENCE_PICTURE = "image";

    public const string STATUS_PICKED = "picked";

    public const string STATUS_TYPED = "custom";

    public const string STATUS_TABLE = "batch";

    public const string STATUS_RANKED = "ranked";

    public const string STATUS_OPEN = "open";

    public const string STATUS_NOT_NEEDED = "not_needed";
}
