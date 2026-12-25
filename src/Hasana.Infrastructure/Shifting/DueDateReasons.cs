using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Domain.Activity;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Shifting;

internal sealed class DueDateReasons(HasanaDbContext db) : IDueDateReasons
{
    public async Task<string?> WriteAsync(string? preset, string text, CancellationToken cancellationToken)
    {
        string? chosen = string.IsNullOrWhiteSpace(preset) ? null : preset.Trim();
        string? details = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        if (chosen is not null && !OrganisationSettings.OTHER_REASON_NAMES.Contains(chosen, StringComparer.OrdinalIgnoreCase))
        {
            string[] presets = await db.Organisations.AsNoTracking().Select(organisation => organisation.DueDateReasonPresets).SingleAsync(cancellationToken);
            if (!presets.Contains(chosen, StringComparer.Ordinal))
                throw new RefusedException(Refusal.UnknownDueDateReasonPreset);
        }

        if (chosen is null)
            return details;

        if (details is null)
            return chosen;

        string combined = $"{chosen}: {details}";
        return combined.Length <= TaskActivity.MAX_VALUE_LENGTH ? combined : combined[..TaskActivity.MAX_VALUE_LENGTH];
    }
}
