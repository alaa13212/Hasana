using Hasana.Domain;

namespace Hasana.Application.Filtering;

/// <summary>A team, project or section a condition can name, a team a Rule can name, or a team or section a Form can send to.</summary>
public sealed record FilterChoice(long Id, string Name) : INamed;
