using System.Data.Common;
using System.Text.RegularExpressions;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Changes;

internal sealed partial class SharedReads(HasanaDbContext db) : ISharedReads
{
    private readonly KnownFacts _facts = new();
    private readonly KnownFacts _rights = new();
    private readonly HashSet<object> _held = [];
    private readonly HeldRows _rows = new();
    private Guid? _changeId;
    private bool _isSharing;
    private bool _isHolding;

    public async Task ShareAsync(Func<Task> steps)
    {
        if (_isSharing)
        {
            await steps();
            return;
        }

        _isSharing = true;
        try
        {
            await steps();
        }
        finally
        {
            _isSharing = false;
            _facts.Clear();
            _held.Clear();
            if (!_isHolding)
                _rights.Clear();
        }
    }

    public Task<T> OnceAsync<T>(object key, Func<Task<T>> read)
    {
        FollowChange();
        return _isSharing ? _facts.OnceAsync(key, read) : read();
    }

    public Task<T> RightsOnceAsync<T>(object key, Func<Task<T>> read)
    {
        FollowChange();
        return _isSharing || _isHolding ? _rights.OnceAsync(key, read) : read();
    }

    public async Task HoldOnceAsync(object key, Func<Task> hold)
    {
        FollowChange();
        if (_held.Contains(key))
            return;

        await hold();
        if (_isSharing && _changeId is not null)
            _held.Add(key);
    }

    public void Note(DbCommand command)
    {
        FollowChange();
        if (!_isSharing && _changeId is null)
            return;

        bool isInChange = _changeId is not null;
        bool isLock = Lock().IsMatch(command.CommandText);
        bool isHeldAlready = isLock && isInChange && _rows.WereHeld(command);
        if (isHeldAlready && _isSharing)
            return;

        if (isLock || RightsWrite().IsMatch(command.CommandText))
            Forget();

        _isHolding |= isLock && isInChange;
    }

    public void Forget()
    {
        _facts.Clear();
        _rights.Clear();
    }

    [GeneratedRegex(@"\bFOR\s+(NO\s+KEY\s+UPDATE|UPDATE|KEY\s+SHARE|SHARE)\b|\bLOCK\s+TABLE\b|\bpg_(try_)?advisory_", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Lock();

    /// <summary>A write to a table that says what people may do in which teams.</summary>
    [GeneratedRegex(@"\b(INSERT\s+INTO|UPDATE|DELETE\s+FROM)\s+(people|team_memberships|teams)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RightsWrite();

    /// <summary>Forgets every fact and lock when another transaction is open than at the last call, or none is any more.</summary>
    private void FollowChange()
    {
        if (db.ChangeId() == _changeId)
            return;

        _changeId = db.ChangeId();
        _isHolding = false;
        _held.Clear();
        _rows.Clear();
        Forget();
    }

    /// <summary>Answers kept by their type and key.</summary>
    private sealed class KnownFacts
    {
        private readonly Dictionary<(Type Type, object Key), object?> _answers = [];

        /// <summary>The kept answer for <paramref name="key" /> or, when there is none, what <paramref name="read" /> answers, which it keeps.</summary>
        public async Task<T> OnceAsync<T>(object key, Func<Task<T>> read)
        {
            if (_answers.TryGetValue((typeof(T), key), out object? kept))
                return (T)kept!;

            T answer = await read();
            _answers[(typeof(T), key)] = answer;
            return answer;
        }

        public void Clear() => _answers.Clear();
    }
}
