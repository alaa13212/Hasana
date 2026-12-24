namespace Hasana.Application.MyWork;

/// <summary>A task of the person's that waits on others, with whom and what it waits on in its row, and the moment the longest of those waits began.</summary>
public sealed record WaitingTask(MyTaskRow Row, DateTimeOffset Since);
