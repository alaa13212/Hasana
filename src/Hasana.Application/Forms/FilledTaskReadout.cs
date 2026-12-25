namespace Hasana.Application.Forms;

/// <summary>What is read beside a task for a Form to be filled in on it: the sender's id, and whether sending lets more people read the task or its subtasks.</summary>
public readonly record struct FilledTaskReadout(long SenderId, bool HasMoreReaders);
