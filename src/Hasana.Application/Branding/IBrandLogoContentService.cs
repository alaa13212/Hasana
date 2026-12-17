namespace Hasana.Application.Branding;

/// <summary>The bytes of logos.</summary>
public interface IBrandLogoContentService
{
    /// <summary>
    ///     The picture of the logo with <paramref name="id" />; null when there is none, or when the logo is a replaced one and the
    ///     session's person is no workspace admin.
    /// </summary>
    Task<LogoContent?> OpenAsync(long id, LogoImage image, CancellationToken cancellationToken);
}
