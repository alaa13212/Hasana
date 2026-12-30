using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.SignIn;

/// <summary>How many wrong passwords in a row were tried for one email, at sign-in and to change the password, whether or not a person has it; removed by the right one, or <see cref="KEPT_FOR" /> after the last.</summary>
[Index(nameof(LastTriedAt))]
public sealed class WrongPasswordCount
{
    /// <summary>How many wrong passwords in a row are tried without a wait.</summary>
    public const int MAX_WITHOUT_WAIT = 10;

    /// <summary>How long after the last wrong password the next one may be tried, once there were <see cref="MAX_WITHOUT_WAIT" />.</summary>
    public static readonly TimeSpan WAIT = TimeSpan.FromMinutes(1);

    /// <summary>How long after the last wrong password the count is kept.</summary>
    public static readonly TimeSpan KEPT_FOR = TimeSpan.FromHours(1);

    /// <summary>The <see cref="TokenHashes.Of" /> of the normalised email.</summary>
    [Key]
    [StringLength(TokenHashes.LENGTH)]
    public string EmailHash { get; set; } = string.Empty;

    /// <summary>The wrong passwords in a row, counted up to <see cref="MAX_WITHOUT_WAIT" />.</summary>
    public int Count { get; set; }

    public DateTimeOffset LastTriedAt { get; set; }
}
