using System.ComponentModel.DataAnnotations;
using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>A validation rule on a form answer, whose failure refuses the form with <see cref="Refusal" />.</summary>
[AttributeUsage(AttributeTargets.Property)]
public abstract class RefusalAttributeBase(Refusal refusal) : ValidationAttribute(refusal.ToString())
{
    /// <summary>What a form whose answer fails this rule is refused for.</summary>
    public Refusal Refusal { get; } = refusal;
}
