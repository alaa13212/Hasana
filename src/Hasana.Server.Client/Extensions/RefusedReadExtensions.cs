using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Extensions;

public static class RefusedReadExtensions
{
    /// <summary>The answer of <paramref name="read" />; <paramref name="instead" /> when it is refused.</summary>
    public static Task<TAnswer> OrIfRefusedAsync<TAnswer>(this Task<TAnswer> read, TAnswer instead) => read.OrIfAsync(_ => true, instead);

    /// <summary>The answer of <paramref name="read" />; <paramref name="instead" /> when there is no connection and this device stored none.</summary>
    public static Task<TAnswer> OrIfOfflineAsync<TAnswer>(this Task<TAnswer> read, TAnswer instead) => read.OrIfAsync(refusal => refusal == Refusal.NoConnection, instead);

    private static async Task<TAnswer> OrIfAsync<TAnswer>(this Task<TAnswer> read, Predicate<Refusal> isPassedOver, TAnswer instead)
    {
        try
        {
            return await read;
        }
        catch (RefusedException refused) when (isPassedOver(refused.Reason))
        {
            return instead;
        }
    }
}
