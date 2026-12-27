using System.Collections.Concurrent;
using System.Data;
using System.Data.Common;
using System.Runtime.CompilerServices;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     The physical connections to one database, each a pool of one with a number. Whoever opens a connection gets the free one with the lowest number, so the few that
///     are used have planned nearly every statement already.
/// </summary>
/// <param name="connectionString">The address of the database.</param>
internal sealed class DatabaseLanes(string connectionString)
{
    private static readonly ConcurrentDictionary<string, DatabaseLanes> ALL = new();
    private static readonly ConditionalWeakTable<DbConnection, Traveller> TRAVELLERS = new();

    private readonly Lock _gate = new();
    private readonly PriorityQueue<Lane, int> _free = new();
    private int _count;

    /// <summary>Puts <paramref name="connection" />, which is about to open, on a free lane until it closes.</summary>
    public static void Enter(DbConnection connection) => TRAVELLERS.GetValue(connection, Traveller.Of).Enter();

    /// <summary>Gives back the lane of <paramref name="connection" />, which did not open.</summary>
    public static void Leave(DbConnection connection)
    {
        if (TRAVELLERS.TryGetValue(connection, out Traveller? traveller))
            traveller.Leave();
    }

    private Lane Take()
    {
        lock (_gate)
        {
            if (_free.TryDequeue(out Lane? lane, out _))
                return lane;

            _count++;
            return new Lane(_count, new NpgsqlConnectionStringBuilder(connectionString) { ApplicationName = $"lane {_count}", MaxPoolSize = 1 }.ConnectionString);
        }
    }

    private void Return(Lane lane)
    {
        lock (_gate)
            _free.Enqueue(lane, lane.Number);
    }

    private sealed record Lane(int Number, string ConnectionString);

    /// <summary>A connection object, which may open and close many times.</summary>
    private sealed class Traveller(DbConnection connection, DatabaseLanes lanes)
    {
        private Lane? _lane;

        public static Traveller Of(DbConnection connection)
        {
            Traveller traveller = new(connection, ALL.GetOrAdd(connection.ConnectionString, address => new DatabaseLanes(address)));
            connection.StateChange += traveller.LeaveOnceClosed;
            return traveller;
        }

        public void Enter()
        {
            Lane lane = lanes.Take();
            _lane = lane;
            connection.ConnectionString = lane.ConnectionString;
        }

        public void Leave()
        {
            if (Interlocked.Exchange(ref _lane, null) is { } lane)
                lanes.Return(lane);
        }

        private void LeaveOnceClosed(object sender, StateChangeEventArgs change)
        {
            if (change.CurrentState == ConnectionState.Closed)
                Leave();
        }
    }
}
