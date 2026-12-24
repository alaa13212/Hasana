namespace Hasana.Infrastructure.Highlighting;

/// <summary>Code and the name of the language it is in, as a code block or a file's ending gives it.</summary>
internal readonly record struct CodeText(string Language, string Content);
