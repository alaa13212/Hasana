using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

/// <summary>Has one kind of the calling test's writes fail until it is disposed.</summary>
internal sealed class FailingWrites : DbCommandInterceptor, IDisposable
{
    private readonly string[] _writes;
    private readonly long? _id;
    private bool _isOver;

    private FailingWrites(HasanaSession server, string[] writes, long? id = null)
    {
        _writes = writes;
        _id = id;
        server.Intercept(this);
    }

    /// <summary>Fails every move of a task in a project.</summary>
    public static FailingWrites OfMoves(ArtTeamCast cast) => new(cast.Workspace.Server, ["UPDATE task_homes "]);

    /// <summary>Fails every move of a task on someone's My Tasks.</summary>
    public static FailingWrites OfMyTasks(ArtTeamCast cast) => new(cast.Workspace.Server, ["INSERT INTO my_task_places ", "UPDATE my_task_places "]);

    /// <summary>Fails every Tag added to a task.</summary>
    public static FailingWrites OfTags(ArtTeamCast cast) => new(cast.Workspace.Server, ["INSERT INTO task_tags "]);

    /// <summary>Fails every statement <paramref name="server" /> sends.</summary>
    public static FailingWrites OfEverything(HasanaSession server) => new(server, [string.Empty]);

    /// <summary>Fails every write on <paramref name="server" /> that holds <paramref name="write" />.</summary>
    public static FailingWrites Of(HasanaSession server, string write) => new(server, [write]);

    /// <summary>Fails every write on <paramref name="server" /> that holds the text of <paramref name="write" /> and is of the row with its id.</summary>
    public static FailingWrites Of(HasanaSession server, (string Text, long Id) write) => new(server, [write.Text], write.Id);

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Refuse(command);
        return ValueTask.FromResult(result);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Refuse(command);
        return ValueTask.FromResult(result);
    }

    public void Dispose() => _isOver = true;

    private bool IsOfRow(DbCommand command) => _id is not { } id
                                               || command.Parameters.Cast<DbParameter>().Any(parameter => parameter.Value is long value && value == id || parameter.Value is IEnumerable<long> values && values.Contains(id));

    private void Refuse(DbCommand command)
    {
        if (!_isOver && _writes.Any(write => command.CommandText.Contains(write, StringComparison.Ordinal)) && IsOfRow(command))
            throw new NpgsqlException("The test fails this write");
    }
}
