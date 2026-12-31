using Hasana.Application.DailyRoutines;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.DailyRoutines;

internal sealed class DailyRoutineService(IDailyRoutineKeeper keeper, ICurrentSession session) : IDailyRoutineService
{
    public Task<DailyRoutineView> GetAsync(CancellationToken cancellationToken) => keeper.ReadAsync(session.RequirePersonId(), cancellationToken);

    public Task SkipTodayAsync(CancellationToken cancellationToken) => keeper.SkipTodayAsync(session.RequirePersonId(), cancellationToken);

    public Task NoteDoneSaidAsync(CancellationToken cancellationToken) => keeper.NoteDoneSaidAsync(session.RequirePersonId(), cancellationToken);
}
