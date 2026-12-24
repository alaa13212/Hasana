using Hasana.Application.TaskTemplates;

namespace Hasana.Server.Client.TaskTemplates;

/// <summary>
///     The order and depths of <paramref name="tasks" />: the task a Task template makes, then its subtasks, each after the one it is under. A
///     subtask is named by its row, from 1, and moves with every subtask under it.
/// </summary>
public sealed class TemplateOutline(List<TemplateTaskForm> tasks)
{
    /// <summary>A key no task has, for one that is not saved yet.</summary>
    private long NewKey => Math.Min(0, tasks.Min(task => task.Key)) - 1;

    /// <summary>Whether the subtask in <paramref name="row" /> can go under the one above it.</summary>
    public bool CanGoUnderAbove(int row) => row > 1 && tasks[row].Depth <= tasks[row - 1].Depth;

    /// <summary>Whether the subtask in <paramref name="row" /> can go up one level.</summary>
    public bool CanGoUpOneLevel(int row) => tasks[row].Depth > 1;

    /// <summary>Moves the subtask in <paramref name="row" /> and those under it <paramref name="levels" /> further down, or up when negative.</summary>
    public void Shift(int row, int levels)
    {
        foreach (TemplateTaskForm task in tasks[row..EndOf(row)])
            task.Depth += levels;
    }

    /// <summary>Adds an empty subtask below the one in <paramref name="row" />, as deep as it; the row of the new one.</summary>
    public int AddBelow(int row)
    {
        int added = EndOf(row);
        tasks.Insert(added, new TemplateTaskForm { Key = NewKey, Depth = Math.Max(1, tasks[row].Depth) });
        return added;
    }

    /// <summary>Adds an empty subtask below all others, under the task itself.</summary>
    public void AddLast() => tasks.Add(new TemplateTaskForm { Key = NewKey, Depth = 1 });

    /// <summary>Removes the subtask in <paramref name="row" /> with those under it, on which none of the others waits any more.</summary>
    public void Remove(int row)
    {
        tasks.RemoveRange(row, EndOf(row) - row);
        HashSet<long> keys = tasks.Select(task => task.Key).ToHashSet();
        foreach (TemplateTaskForm task in tasks)
            task.BlockedBy.RemoveAll(link => !keys.Contains(link.BlockingKey));
    }

    /// <summary>Moves the subtask in <paramref name="row" /> to where it was dropped: the row <paramref name="to" />, counted without it but with those under it.</summary>
    public void Drop(int row, int to)
    {
        int under = EndOf(row) - row - 1;
        if (to < row)
            MoveBlock(row, to);
        else if (to > row + under)
            MoveBlock(row, to - under);
    }

    /// <summary>Moves the subtask in <paramref name="row" /> above the one before it on its level, or above the one it is under; the row it is in then.</summary>
    public int MoveUp(int row)
    {
        if (row == 1)
            return row;

        int above = row - 1;
        while (tasks[above].Depth > tasks[row].Depth)
            above--;

        return MoveBlock(row, Math.Max(1, above));
    }

    /// <summary>Moves the subtask in <paramref name="row" /> below the one after it on its level, or below the next one; the row it is in then.</summary>
    public int MoveDown(int row)
    {
        int next = EndOf(row);
        if (next == tasks.Count)
            return row;

        int below = tasks[next].Depth == tasks[row].Depth ? EndOf(next) : next + 1;
        return MoveBlock(row, row + below - next);
    }

    /// <summary>The row after the last subtask under the one in <paramref name="row" />.</summary>
    private int EndOf(int row)
    {
        int end = row + 1;
        while (end < tasks.Count && tasks[end].Depth > tasks[row].Depth)
            end++;

        return end;
    }

    /// <summary>Moves the subtask in <paramref name="row" /> with those under it to the row <paramref name="to" /> among the others, as deep as it can stay there.</summary>
    private int MoveBlock(int row, int to)
    {
        List<TemplateTaskForm> moved = tasks[row..EndOf(row)];
        tasks.RemoveRange(row, moved.Count);
        int shallowest = to < tasks.Count ? tasks[to].Depth : 1;
        int levels = Math.Clamp(moved[0].Depth, shallowest, tasks[to - 1].Depth + 1) - moved[0].Depth;
        foreach (TemplateTaskForm task in moved)
            task.Depth += levels;

        tasks.InsertRange(to, moved);
        return to;
    }
}
