using Hasana.Domain;

namespace Hasana.Application.Filtering;

/// <summary>A team, project or section a condition can name.</summary>
public sealed record FilterChoice(long Id, string Name) : INamed;
