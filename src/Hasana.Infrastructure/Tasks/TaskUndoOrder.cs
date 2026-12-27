namespace Hasana.Infrastructure.Tasks;

/// <summary>The order in which each kind of task change runs on Undo.</summary>
internal enum TaskUndoOrder
{
    Assignment,
    Dates,
    Merge,
    Status,
}
