using Hasana.Infrastructure.Changes;

namespace Hasana.Infrastructure.Extensions;

internal static class SharedReadsExtensions
{
    /// <summary>What <paramref name="read" /> answers, its steps sharing what <see cref="ISharedReads" /> reads.</summary>
    public static async Task<T> ReadTogetherAsync<T>(this ISharedReads reads, Func<Task<T>> read)
    {
        T answer = default!;
        await reads.ShareAsync(async () => { answer = await read(); });
        return answer;
    }
}
