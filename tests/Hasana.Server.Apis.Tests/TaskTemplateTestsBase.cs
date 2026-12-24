using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Tests of Task templates that each start on an <see cref="ArtTeamCast" /> of their own, on a Wednesday.</summary>
public abstract class TaskTemplateTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    private protected static readonly DateOnly WEDNESDAY = new(2026, 12, 16);

    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The database container, for a test that starts a workspace of its own.</summary>
    private protected PostgresContainer Postgres { get; } = postgres;

    private protected ArtTeamCast Cast { get; private set; } = null!;

    private protected TaskTemplateCast Templates { get; private set; } = null!;

    private protected TestWorkspace Workspace => Cast.Workspace;

    private protected TestWorkspace.Member Mona => Cast.Mona;

    private protected TestWorkspace.Member Sami => Cast.Sami;

    public async ValueTask InitializeAsync()
    {
        Cast = await ArtTeamCast.StartAsync(Postgres, WEDNESDAY);
        Templates = new TaskTemplateCast(Cast);
        await PrepareAsync();
    }

    public async ValueTask DisposeAsync() => await Cast.DisposeAsync();

    /// <summary>Adds what every test of the class needs besides the cast.</summary>
    private protected virtual Task PrepareAsync() => Task.CompletedTask;

    /// <summary>Marks the attachment's file straight in the database, as a scan would.</summary>
    private protected async Task SetScanAsync(long attachmentId, ScanState scan)
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        await db.Attachments.Where(file => file.Id == attachmentId).ExecuteUpdateAsync(setters => setters.SetProperty(file => file.Scan, scan), Ct);
    }
}
