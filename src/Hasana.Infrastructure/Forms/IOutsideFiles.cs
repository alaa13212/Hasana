using Hasana.Application.Forms;

namespace Hasana.Infrastructure.Forms;

/// <summary>The files people without an account upload for Public forms.</summary>
internal interface IOutsideFiles : IPublicFormFileService
{
    /// <summary>Whether the install takes files from them, which it does with a malware scanner.</summary>
    bool CanTake { get; }

    /// <summary>The most bytes one may be; null while none are taken.</summary>
    Task<long?> FindSizeLimitAsync(CancellationToken cancellationToken);

    /// <summary>The id of the attachment <paramref name="seal" /> was given for; null when Hasana did not make it.</summary>
    long? FindIdOf(string? seal);
}
