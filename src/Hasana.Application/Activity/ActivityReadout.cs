using Hasana.Domain.People;

namespace Hasana.Application.Activity;

/// <summary>What is read beside one entry of a task's activity history to show it.</summary>
/// <param name="Target">The person the entry assigned the task to, or null when it assigns nobody.</param>
/// <param name="RevisionId">The description revision the entry kept, or null when it kept none.</param>
public readonly record struct ActivityReadout(Person? Target, long? RevisionId);
