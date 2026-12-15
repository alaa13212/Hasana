namespace Hasana.Domain.Tasks;

/// <summary>What changing or accepting a task's Due date did.</summary>
public readonly record struct DueDateChange(DateOnly? From, DateOnly? To, bool DidPassRequested, bool ShouldTellRequester);
