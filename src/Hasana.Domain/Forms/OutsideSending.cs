using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Forms;

/// <summary>The sending of one Outside request, kept for a day to limit how many come from one internet connection.</summary>
[Index(nameof(Connection), nameof(At))]
[Index(nameof(At))]
public sealed class OutsideSending
{
    /// <summary>How many Outside requests one connection sends within <see cref="LIMITED_OVER" />, over all Public forms.</summary>
    public const int MAX_PER_CONNECTION = 20;

    public const int MAX_CONNECTION_LENGTH = 45;

    /// <summary>How many uploaded files one Outside request takes, over all its questions.</summary>
    public const int MAX_FILES = 10;

    /// <summary>The most bytes a file of an Outside request may be, unless the Attachment size limit is lower.</summary>
    public const long MAX_FILE_BYTES = 25 * 1024 * 1024;

    /// <summary>The time over which the sendings and the uploaded files of one connection are counted.</summary>
    public static readonly TimeSpan LIMITED_OVER = TimeSpan.FromHours(1);

    /// <summary>How long a sending, and with it the connection's address, is kept.</summary>
    public static readonly TimeSpan KEPT_FOR = TimeSpan.FromDays(1);

    public long Id { get; set; }

    /// <summary>The address of the connection the request came from.</summary>
    [StringLength(MAX_CONNECTION_LENGTH)] public string Connection { get; set; } = string.Empty;

    public DateTimeOffset At { get; set; }
}
