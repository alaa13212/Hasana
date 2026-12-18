namespace Hasana.Application.Agents;

/// <summary>A custom field value an agent sets: text, a number, or a Dropdown's option by name; none of them clears it.</summary>
public sealed record AgentFieldChange(long FieldId, string? Text = null, decimal? Number = null, string? Option = null);
