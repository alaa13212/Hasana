namespace Hasana.Infrastructure.Tasks;

/// <summary>Which rows of a list to read: how many to skip and how many to take.</summary>
internal readonly record struct TaskRowsWindow(int Offset, int Count);
