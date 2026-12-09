using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Application.Setup;

namespace Hasana.Infrastructure.Organisations;

/// <summary>The organisation that runs this install and its organisation settings; its one row exists once setup has run.</summary>
internal sealed class Organisation
{
    /// <summary>The id of the one row, so a second setup cannot add another.</summary>
    public const int ID = 1;

    private const int MAX_TIME_ZONE_LENGTH = 100;
    private const int MAX_LANGUAGE_LENGTH = 10;

    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int Id { get; set; } = ID;

    [StringLength(SetupForm.MAX_NAME_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The IANA time zone, such as Asia/Riyadh.</summary>
    [StringLength(MAX_TIME_ZONE_LENGTH)] public string TimeZone { get; set; } = string.Empty;

    /// <summary>The days of the one work week.</summary>
    public DayOfWeek[] WorkWeek { get; set; } = [];

    /// <summary>The code of the workspace default language, such as ar.</summary>
    [StringLength(MAX_LANGUAGE_LENGTH)] public string DefaultLanguage { get; set; } = string.Empty;

    public DateTimeOffset SetUpAt { get; set; }
}
