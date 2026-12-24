namespace Hasana.Infrastructure.Highlighting;

/// <summary>The code blocks of each text whose colours a page asks for.</summary>
/// <param name="PersonId">The person who reads the page; null for work of Hasana's own.</param>
/// <param name="Wait">How long the page waits for colours that are not ready.</param>
internal sealed record CodeRequest(IReadOnlyList<IReadOnlyList<CodeText>> Texts, long? PersonId, TimeSpan Wait);
