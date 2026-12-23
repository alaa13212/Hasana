using Hasana.Domain.Projects;

namespace Hasana.Server.Client.Tests;

/// <summary>What one load of a <see cref="NamedViewProbePage" /> asked by.</summary>
public sealed record ProbeLoad(long ProjectId, string? Where, TaskSort Sort, string? Extra);
