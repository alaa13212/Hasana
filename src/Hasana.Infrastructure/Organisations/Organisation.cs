using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Localisation;
using Hasana.Domain.Names;

namespace Hasana.Infrastructure.Organisations;

/// <summary>The organisation that runs this install and its organisation settings; its one row exists once setup has run.</summary>
internal sealed class Organisation
{
    /// <summary>The id of the one row.</summary>
    public const int ID = 1;

    private const int MAX_TIME_ZONE_LENGTH = 100;

    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int Id { get; set; } = ID;

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The IANA time zone, such as Asia/Riyadh.</summary>
    [StringLength(MAX_TIME_ZONE_LENGTH)] public string TimeZone { get; set; } = string.Empty;

    /// <summary>The days of the one work week.</summary>
    public DayOfWeek[] WorkWeek { get; set; } = [];

    /// <summary>The workspace default language.</summary>
    public Language DefaultLanguage { get; set; } = Language.WORKSPACE_DEFAULT;

    public DateTimeOffset SetUpAt { get; set; }
}
