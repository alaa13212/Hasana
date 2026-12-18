using Hasana.Application.Filtering;

namespace Hasana.Server.Client.Components;

/// <summary>A value a person may pick for an operator they are typing: its words, a detail that tells it from others of its name, and the condition picking it adds.</summary>
public sealed record SuggestedValue(string Text, string? Detail, FilterCondition Condition);
