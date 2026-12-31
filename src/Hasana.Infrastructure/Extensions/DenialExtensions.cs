using Hasana.Application.Refusals;
using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Extensions;

internal static class DenialExtensions
{
    /// <summary>Throws a <see cref="RefusedException" /> when <paramref name="denial" /> is present.</summary>
    public static void ThrowIfDenied<TDenial>(this TDenial? denial)
        where TDenial : struct, Enum
    {
        if (denial is not { } reason)
            return;

        throw new RefusedException(reason switch
        {
            ReviewActionDenial action => action.ToRefusal(),
            KindDenial kind => kind.ToRefusal(),
            ExpectedDenial expected => expected.ToRefusal(),
            _ => throw new ArgumentOutOfRangeException(nameof(denial)),
        });
    }
}
