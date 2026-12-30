using Hasana.Application.Rules;

namespace Hasana.Server.Client.Components;

/// <summary>A thing with <paramref name="Name" /> that the person asks to remove.</summary>
/// <param name="Query">What asks which Rules and Forms use it.</param>
/// <param name="RemoveAsync">Removes it through what it is given, which runs a call unless Rules or Forms use the thing and tells whether it did; may show the thing as removed meanwhile.</param>
public sealed record RuleUseRemoval(RuleUseQuery Query, string Name, Func<Func<Func<Task>, Task<bool>>, Task> RemoveAsync);
