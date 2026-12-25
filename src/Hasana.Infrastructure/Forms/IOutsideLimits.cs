using Hasana.Application.Refusals;
using Hasana.Domain.Forms;

namespace Hasana.Infrastructure.Forms;

/// <summary>The limits on what people without an account read and send of Public forms.</summary>
internal interface IOutsideLimits
{
    /// <summary>Counts one more read from the visitor's connection; refuses with <see cref="Refusal.TooManyFromConnection" /> when it makes too many.</summary>
    void CountRead();

    /// <summary>Counts one more file from the visitor's connection; refuses with <see cref="Refusal.TooManyFromConnection" /> when it adds too many.</summary>
    void CountUpload();

    /// <summary>Refuses with <see cref="Refusal.FormFullToday" /> a Form that takes no more Outside requests today.</summary>
    Task RequireNotFullAsync(long formId, CancellationToken cancellationToken);

    /// <summary>
    ///     Takes one of the places left for Outside requests, within a change that holds the project of <paramref name="form" />, and tells the team that owns it when that was
    ///     the last one today; refuses with <see cref="Refusal.TooManyFromConnection" /> or <see cref="Refusal.FormFullToday" /> when none is left. A change that is not saved gives the place back.
    /// </summary>
    Task TakePlaceAsync(Form form, CancellationToken cancellationToken);
}
