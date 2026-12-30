using System.ComponentModel.DataAnnotations;
using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>A validation rule on a form answer, whose failure refuses the form with <see cref="Refusal" />.</summary>
[AttributeUsage(AttributeTargets.Property)]
public abstract class RefusalAttributeBase(Refusal refusal) : ValidationAttribute(refusal.ToString())
{
    /// <summary>What a form whose answer fails this rule is refused for.</summary>
    public Refusal Refusal { get; } = refusal;

    /// <summary>The name of a Boolean property of the form; when set, the rule holds only while that answer is true.</summary>
    public string? When { get; set; }

    /// <summary>The name of a Boolean property of the form; when set, the rule holds only while that answer is false.</summary>
    public string? Unless { get; set; }

    /// <summary>Whether this rule holds for <paramref name="form" />'s answers, given <see cref="When" /> and <see cref="Unless" />.</summary>
    public bool HoldsFor(object form) =>
        (When is null || IsTrue(form, When)) && (Unless is null || !IsTrue(form, Unless));

    /// <summary>Whether a form refused with <paramref name="refusal" /> is refused for this answer.</summary>
    public virtual bool IsAbout(Refusal refusal) => refusal == Refusal;

    /// <summary>The name in <paramref name="value" /> that breaks this rule; null where the refusal names none.</summary>
    public virtual string? NameBreaking(object? value) => null;

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext) =>
        HoldsFor(validationContext.ObjectInstance) ? base.IsValid(value, validationContext) : ValidationResult.Success;

    private static bool IsTrue(object form, string property) => form.GetType().GetProperty(property)?.GetValue(form) is true;
}
