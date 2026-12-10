using Hasana.Application.Refusals;
using Hasana.Application.Settings;

namespace Hasana.Application.Validation;

/// <summary>
///     The answer is at most <see cref="OrganisationSettings.MAX_DUE_DATE_REASON_PRESETS" /> presets, each named and
///     at most <see cref="OrganisationSettings.MAX_DUE_DATE_REASON_PRESET_LENGTH" /> characters trimmed.
/// </summary>
public sealed class ValidReasonPresetsAttribute() : RefusalAttributeBase(Refusal.InvalidDueDateReasonPreset)
{
    public override bool IsValid(object? value) =>
        value is IReadOnlyCollection<string> presets &&
        presets.Count <= OrganisationSettings.MAX_DUE_DATE_REASON_PRESETS &&
        presets.All(preset => !string.IsNullOrWhiteSpace(preset) && preset.Trim().Length <= OrganisationSettings.MAX_DUE_DATE_REASON_PRESET_LENGTH);
}
