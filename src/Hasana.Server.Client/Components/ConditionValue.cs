namespace Hasana.Server.Client.Components;

/// <summary>One value a condition of a filter compares with, as it is shown, and whether what it names is gone.</summary>
public readonly record struct ConditionValue(string Text, bool IsGone = false);
