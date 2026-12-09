using System.Reflection;
using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The <see cref="RefusalAttributeBase" /> rules on a form's properties, checked against its answers.</summary>
public static class RefusalRules
{
    /// <summary>Every rule <paramref name="form" />'s answers fail, in the order its properties are declared; empty when it is complete.</summary>
    public static IReadOnlyList<FieldRefusal> Check(object form) =>
        RulesOf(form.GetType())
            .Where(rule => rule.Attribute.HoldsFor(form) && !rule.Attribute.IsValid(rule.Property.GetValue(form)))
            .Select(rule => new FieldRefusal(rule.Property.Name, rule.Attribute.Refusal))
            .ToList();

    /// <summary>Refuses with the first rule <paramref name="form" />'s answers fail, if any.</summary>
    public static void Enforce(object form)
    {
        if (Check(form) is [{ } first, ..])
            throw new RefusedException(first.Refusal);
    }

    /// <summary>The property of <paramref name="formType" /> whose rule refuses with <paramref name="refusal" />; null when no answer does.</summary>
    public static string? FieldOf(Type formType, Refusal refusal) =>
        RulesOf(formType).Where(rule => rule.Attribute.Refusal == refusal).Select(rule => rule.Property.Name).FirstOrDefault();

    private static IEnumerable<(PropertyInfo Property, RefusalAttributeBase Attribute)> RulesOf(Type formType) =>
        from property in formType.GetProperties().OrderBy(property => property.MetadataToken)
        from attribute in property.GetCustomAttributes<RefusalAttributeBase>()
        select (property, attribute);
}
