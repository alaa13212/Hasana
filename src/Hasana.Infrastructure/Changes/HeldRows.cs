using System.Data.Common;
using System.Text.RegularExpressions;

namespace Hasana.Infrastructure.Changes;

/// <summary>The rows that the open change locked by their ids.</summary>
internal sealed partial class HeldRows
{
    private readonly Dictionary<(string Table, long Id), RowLock> _rows = [];

    /// <summary>Notes the rows that <paramref name="command" /> locks by their ids; answers whether it locks nothing else and the change held them all at least as firmly before.</summary>
    public bool WereHeld(DbCommand command)
    {
        bool isHeld = true;
        foreach (string statement in command.CommandText.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            isHeld &= LockById().Match(statement) is { Success: true } found && WereHeld(found, command.Parameters);

        return isHeld;
    }

    public void Clear() => _rows.Clear();

    /// <summary>A statement that only locks the rows of one table with the ids in a parameter.</summary>
    [GeneratedRegex(@"^SELECT \w+ FROM (?<table>\w+) WHERE id = (ANY\((?<ids>@\w+)\)|(?<ids>@\w+))( ORDER BY id)? FOR (?<lock>NO KEY UPDATE|UPDATE|KEY SHARE|SHARE)$")]
    private static partial Regex LockById();

    private static long[]? IdsIn(object? value) => value switch
    {
        long id => [id],
        long[] ids => ids,
        _ => null,
    };

    private static RowLock LockOf(string words) => words switch
    {
        "KEY SHARE" => RowLock.KeyShare,
        "SHARE" => RowLock.Share,
        "NO KEY UPDATE" => RowLock.NoKeyUpdate,
        _ => RowLock.Update,
    };

    private bool WereHeld(Match found, DbParameterCollection parameters)
    {
        if (IdsIn(parameters[found.Groups["ids"].Value].Value) is not { } ids)
            return false;

        RowLock wanted = LockOf(found.Groups["lock"].Value);
        bool isHeld = true;
        foreach (long id in ids)
        {
            (string Table, long Id) row = (found.Groups["table"].Value, id);
            if (_rows.TryGetValue(row, out RowLock held) && held >= wanted)
                continue;

            _rows[row] = wanted;
            isHeld = false;
        }

        return isHeld;
    }

    /// <summary>How firmly a row is locked, the weakest first.</summary>
    private enum RowLock
    {
        KeyShare,
        Share,
        NoKeyUpdate,
        Update,
    }
}
