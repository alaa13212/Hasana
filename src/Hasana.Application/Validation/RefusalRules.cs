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
            .Select(rule => new FieldRefusal(rule.Property.Name, rule.Attribute.Refusal, rule.Attribute.NameBreaking(rule.Property.GetValue(form))))
            .ToList();

    /// <summary>Refuses with the first rule the answers of <paramref name="form" />, or of its parts, fail, if any.</summary>
    public static void Enforce(object form)
    {
        foreach (object part in FormsOf(form))
        {
            if (Check(part) is [{ } first, ..])
                throw new RefusedException(first.Refusal);
        }
    }

    /// <summary><paramref name="form" />, then its parts when it is an <see cref="ICompositeForm" />.</summary>
    public static IEnumerable<object> FormsOf(object form) => form is ICompositeForm composite ? composite.Parts.Prepend(form) : [form];

    /// <summary>The property of <paramref name="formType" /> that <paramref name="refusal" /> is about; null when no answer does.</summary>
    public static string? FieldOf(Type formType, Refusal refusal) =>
        RulesOf(formType).Where(rule => rule.Attribute.IsAbout(refusal)).Select(rule => rule.Property.Name).FirstOrDefault();

    private static IEnumerable<(PropertyInfo Property, RefusalAttributeBase Attribute)> RulesOf(Type formType) =>
        from property in formType.GetProperties().OrderBy(property => property.MetadataToken)
        from attribute in property.GetCustomAttributes<RefusalAttributeBase>()
        select (property, attribute);
}
