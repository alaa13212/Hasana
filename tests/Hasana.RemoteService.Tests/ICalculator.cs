using Microsoft.AspNetCore.Authorization;

namespace Hasana.RemoteService.Tests;

[RemoteService]
public interface ICalculator
{
    Task<Sum> AddAsync(int left, int right, CancellationToken cancellationToken);

    Task DivideByZeroAsync(CancellationToken cancellationToken);

    Task RefuseAsync(string reason, CancellationToken cancellationToken);

    Task<string> RepeatAsync(string text, int times, CancellationToken cancellationToken);

    [SecretAnswer]
    Task<string> RepeatSecretAsync(string text, int times, CancellationToken cancellationToken);

    [AllowAnonymous]
    Task<int> CountLettersAsync(string text, CancellationToken cancellationToken);

    [Authorize(Policy = "Admins")]
    Task<int> SecretAsync(CancellationToken cancellationToken);
}
