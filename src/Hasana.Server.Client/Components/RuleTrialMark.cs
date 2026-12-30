namespace Hasana.Server.Client.Components;

/// <summary>What a tried task makes of one step of a Rule.</summary>
public enum RuleTrialMark
{
    /// <summary>The task passes the Rule's own conditions.</summary>
    Passes,

    /// <summary>The task takes the Branch.</summary>
    Taken,

    /// <summary>The action would run.</summary>
    Runs,

    /// <summary>The task does not get past the conditions, into the Branch or to the action.</summary>
    PassedOver,
}
