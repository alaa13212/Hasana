using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>A form answer that fails a rule: the property's name, what the form is refused for and the name in the answer that breaks the rule, if one does.</summary>
public readonly record struct FieldRefusal(string Field, Refusal Refusal, string? Name = null);
