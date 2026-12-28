using System.Data.Common;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Infrastructure.Changes;

/// <summary>Shows <see cref="ISharedReads" /> every statement before it is sent.</summary>
internal sealed class SharedReadsInterceptor : DbCommandInterceptor
{
    public override DbCommand CommandInitialized(CommandEndEventData eventData, DbCommand result)
    {
        eventData.Scoped<ISharedReads>().Note(result);
        return result;
    }
}
