using Hasana.Application.Refusals;
using Hasana.Application.Settings;

namespace Hasana.Application.Validation;

/// <summary>No name in the answer is one of <see cref="OrganisationSettings.OTHER_REASON_NAMES" />, ignoring case and spaces.</summary>
public sealed class NotOtherReasonAttribute() : RefusalAttributeBase(Refusal.OtherDueDateReasonPreset)
{
    public override bool IsValid(object? value) =>
        value is IReadOnlyCollection<string?> names &&
        !names.Any(name => OrganisationSettings.OTHER_REASON_NAMES.Contains(WithoutSpaces(name), StringComparer.OrdinalIgnoreCase));

    private static string WithoutSpaces(string? name) => string.Concat((name ?? string.Empty).Where(letter => !char.IsWhiteSpace(letter)));
}
