using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Extensions;

public static class RefusedReadExtensions
{
    /// <summary>The answer of <paramref name="read" />; <paramref name="instead" /> when it is refused.</summary>
    public static async Task<TAnswer> OrIfRefusedAsync<TAnswer>(this Task<TAnswer> read, TAnswer instead)
    {
        try
        {
            return await read;
        }
        catch (RefusedException)
        {
            return instead;
        }
    }
}
