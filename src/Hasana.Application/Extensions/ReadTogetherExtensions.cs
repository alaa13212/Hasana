using Hasana.Application.Reading;

namespace Hasana.Application.Extensions;

public static class ReadTogetherExtensions
{
    /// <summary>What <paramref name="read" /> answers, its steps sharing what they read.</summary>
    public static async Task<T> ReadTogetherAsync<T>(this IReadSharing sharing, Func<Task<T>> read)
    {
        T answer = default!;
        await sharing.ShareAsync(async () => { answer = await read(); });
        return answer;
    }
}
