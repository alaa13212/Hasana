using System.Data.Common;
using Hasana.Application.SignIn;
using Hasana.Domain.Reports;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Reports;

internal sealed class OpenedReports(HasanaDbContext db, ICurrentSession session, TimeProvider clock, ILogger<OpenedReports> logger) : IOpenedReports
{
    private static readonly TimeSpan LONGEST_WAIT = TimeSpan.FromSeconds(2);

    public async Task RememberAsync(ReportSubject subject, CancellationToken cancellationToken)
    {
        long callerId = session.RequirePersonId();
        DateTimeOffset now = clock.GetUtcNow();
        using CancellationTokenSource waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        waiting.CancelAfter(LONGEST_WAIT);
        try
        {
            if (await db.OpenedReports.Where(OpenedReport.IsOf(callerId, subject)).ExecuteUpdateAsync(set => set.SetProperty(opened => opened.OpenedAt, now), waiting.Token) > 0)
                return;

            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO opened_reports (person_id, team_id, project_id, portfolio_id, opened_at)
                VALUES ({callerId}, {subject.TeamId}, {subject.ProjectId}, {subject.PortfolioId}, {now}) ON CONFLICT DO NOTHING
                """, waiting.Token);
        }
        catch (Exception exception) when (exception is DbException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning(exception, "Opened Report not remembered for PersonId={PersonId} Kind={Kind} SubjectId={SubjectId}", callerId, subject.Kind, subject.Id);
        }
    }
}
