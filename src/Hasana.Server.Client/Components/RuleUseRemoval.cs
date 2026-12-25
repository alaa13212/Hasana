using Hasana.Application.Rules;

namespace Hasana.Server.Client.Components;

/// <summary>A thing with <paramref name="Name" /> that the person asks to remove, and what removes it.</summary>
public sealed record RuleUseRemoval(RuleUseQuery Query, string Name, Func<Task> RemoveAsync);
