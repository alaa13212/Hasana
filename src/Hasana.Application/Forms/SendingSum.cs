using System.Globalization;
using Hasana.Domain.Extensions;

namespace Hasana.Application.Forms;

/// <summary>A sum the browser of someone without an account works out before it sends a Public form: which number, put after <c>Salt</c>, has the hash <c>Result</c>. <c>Seal</c> goes back with the answer.</summary>
public sealed record SendingSum(string Salt, string Result, string Seal)
{
    /// <summary>The answer is below this number.</summary>
    public const int NUMBERS = 10_000;

    /// <summary>How many numbers are tried before the browser gets a turn to do something else.</summary>
    private const int TRIES_AT_ONCE = 200;

    /// <summary>The sum that <paramref name="answer" /> is the answer to.</summary>
    public static SendingSum From(string salt, SumAnswer answer) => new(salt, ResultOf(salt, answer.Number), answer.Seal);

    /// <summary>Works the sum out.</summary>
    public async Task<SumAnswer> SolveAsync()
    {
        for (int number = 0; number < NUMBERS; number++)
        {
            if (ResultOf(Salt, number) == Result)
                return new SumAnswer(Seal, number);

            if (number % TRIES_AT_ONCE == TRIES_AT_ONCE - 1)
                await Task.Yield();
        }

        throw new InvalidOperationException("The sum has no answer.");
    }

    private static string ResultOf(string salt, int number) => TokenHashes.Of(string.Create(CultureInfo.InvariantCulture, $"{salt}:{number}"));
}
