namespace Hasana.Infrastructure.Highlighting;

/// <summary>A coloured part of a line of code.</summary>
internal readonly record struct CodeSpan(int Start, int End, CodeColour Colour);
