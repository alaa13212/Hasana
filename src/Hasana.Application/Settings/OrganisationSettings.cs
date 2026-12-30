using Hasana.Domain.Organisations;

namespace Hasana.Application.Settings;

/// <summary>The organisation settings new work follows, and the install's upload ceiling they stay within.</summary>
public sealed record OrganisationSettings : OrganisationSettingValues
{
    /// <summary>The most Due date reason presets an organisation keeps, not counting Other.</summary>
    public const int MAX_DUE_DATE_REASON_PRESETS = 20;

    /// <summary>The most characters a Due date reason preset's name has, trimmed.</summary>
    public const int MAX_DUE_DATE_REASON_PRESET_LENGTH = 100;

    /// <summary>Other's name in each listed language, which no Due date reason preset takes.</summary>
    public static readonly IReadOnlyList<string> OTHER_REASON_NAMES = ["Other", "أخرى"];

    /// <summary>The install's upload ceiling in megabytes, set in install configuration.</summary>
    public int UploadCeilingMegabytes { get; init; }

    public OrganisationSettings()
    {
    }

    private OrganisationSettings(OrganisationSettingValues values) : base(values)
    {
    }

    /// <summary>The settings <paramref name="organisation" /> holds, with its attachment size limit kept within the upload ceiling.</summary>
    public static OrganisationSettings From(Organisation organisation, int uploadCeilingMegabytes) =>
        new(OrganisationSettingValues.Of(organisation, uploadCeilingMegabytes)) { UploadCeilingMegabytes = uploadCeilingMegabytes };

    /// <summary>A form holding these settings, for a workspace admin to change.</summary>
    public OrganisationSettingsForm ToForm() => OrganisationSettingsForm.From(this);
}
