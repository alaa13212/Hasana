using Hasana.Application.Localisation;
using Hasana.Domain.Localisation;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IPersonLanguageService" /> that records the languages saved.</summary>
internal sealed class StubPersonLanguageService : IPersonLanguageService
{
    public List<Language?> Saved { get; } = new();

    public Task SaveAsync(Language? language, CancellationToken cancellationToken)
    {
        Saved.Add(language);
        return Task.CompletedTask;
    }
}
