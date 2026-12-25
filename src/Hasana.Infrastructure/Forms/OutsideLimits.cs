using Hasana.Application.Calendar;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Domain.Forms;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Forms;

internal sealed class OutsideLimits(
    HasanaDbContext db,
    IVisitorConnection connection,
    IWorkingCalendarService calendar,
    INoticeProducer notices,
    TimeProvider clock) : IOutsideLimits
{
    public void CountRead() => RequireCounted(connection.TryRead());

    public void CountUpload() => RequireCounted(connection.TryUpload());

    public async Task RequireNotFullAsync(long formId, CancellationToken cancellationToken) =>
        RequireNotFull(await db.OutsideDays.AsNoTracking().SingleOrDefaultAsync(day => day.FormId == formId, cancellationToken), await ReadTodayAsync(cancellationToken));

    public async Task TakePlaceAsync(Form form, CancellationToken cancellationToken)
    {
        await TakePlaceOfConnectionAsync(cancellationToken);
        DateOnly today = await ReadTodayAsync(cancellationToken);
        OutsideDay? counted = await db.OutsideDays.SingleOrDefaultAsync(day => day.FormId == form.Id, cancellationToken);
        RequireNotFull(counted, today);
        if (counted is null)
        {
            counted = new OutsideDay { FormId = form.Id };
            db.OutsideDays.Add(counted);
        }

        counted.Count(today);
        if (counted.IsFullOn(today))
            await notices.ProduceFormFullAsync(form, cancellationToken);
    }

    private static void RequireCounted(bool isCounted)
    {
        if (!isCounted)
            throw new RefusedException(Refusal.TooManyFromConnection);
    }

    private static void RequireNotFull(OutsideDay? counted, DateOnly today)
    {
        if (counted?.IsFullOn(today) == true)
            throw new RefusedException(Refusal.FormFullToday);
    }

    private async Task TakePlaceOfConnectionAsync(CancellationToken cancellationToken)
    {
        string address = connection.Address;
        await db.HoldVisitorConnectionAsync(address, cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset since = now - OutsideSending.LIMITED_OVER;
        if (await db.OutsideSendings.CountAsync(sending => sending.Connection == address && sending.At > since, cancellationToken) >= OutsideSending.MAX_PER_CONNECTION)
            throw new RefusedException(Refusal.TooManyFromConnection);

        db.OutsideSendings.Add(new OutsideSending { Connection = address, At = now });
    }

    private async Task<DateOnly> ReadTodayAsync(CancellationToken cancellationToken) => (await calendar.ReadCalendarAsync(clock, cancellationToken)).Today;
}
