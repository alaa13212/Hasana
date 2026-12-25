using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Localisation;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Localisation;

/// <summary>The language a person reads Hasana in, which their emails use, and their notices on a page that names no language.</summary>
[RemoteService]
public interface IPersonLanguageService
{
    /// <summary>Saves the signed-in person's language, even while they must add an authenticator code; refuses with <see cref="Refusal.UnlistedLanguage" /> when it is null.</summary>
    [Authorize(Policy = SessionPolicy.NAME)]
    Task SaveAsync(Language? language, CancellationToken cancellationToken);
}
