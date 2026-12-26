namespace Hasana.RemoteService.Tests;

internal sealed class Calculator : ICalculator
{
    public Task<Sum> AddAsync(int left, int right, CancellationToken cancellationToken) =>
        Task.FromResult(new Sum(left + right, $"{left} + {right}"));

    public Task DivideByZeroAsync(CancellationToken cancellationToken) => throw new DivideByZeroException("Secret server detail");

    public Task RefuseAsync(string reason, CancellationToken cancellationToken) => throw new RefusedException(reason);

    public Task<string> RepeatAsync(string text, int times, CancellationToken cancellationToken) =>
        Task.FromResult(string.Concat(Enumerable.Repeat(text, times)));

    public Task<string> RepeatSecretAsync(string text, int times, CancellationToken cancellationToken) => RepeatAsync(text, times, cancellationToken);

    public Task<int> CountLettersAsync(string text, CancellationToken cancellationToken) => Task.FromResult(text.Length);

    public Task<int> SecretAsync(CancellationToken cancellationToken) => Task.FromResult(42);
}
