using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Extensions;

internal static class RefusalExtensions
{
    /// <summary>Throws a <see cref="RefusedException" /> with <paramref name="refusal" />.</summary>
    public static void Throw(this Refusal refusal) => throw new RefusedException(refusal);

    /// <summary>Waits for <paramref name="step" />, refusing with <paramref name="refusal" /> where it refuses with <see cref="Refusal.UnknownProject" />.</summary>
    public static async Task RefuseUnknownProjectAsAsync(this Task step, Refusal refusal)
    {
        try
        {
            await step;
        }
        catch (RefusedException refused) when (refused.Reason == Refusal.UnknownProject)
        {
            throw new RefusedException(refusal);
        }
    }
}
