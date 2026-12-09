using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>A form answer that fails a rule: the property's name and what the form is refused for.</summary>
public readonly record struct FieldRefusal(string Field, Refusal Refusal);
