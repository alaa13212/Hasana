namespace Hasana.Infrastructure.Highlighting;

/// <summary>Who asks for a place in the workshop, and of which kind.</summary>
/// <param name="PersonId">The person the work is for, whose share of the places bounds it; null for work of Hasana's own, which no share bounds.</param>
internal readonly record struct TextAsker(TextPlace Place, long? PersonId);
