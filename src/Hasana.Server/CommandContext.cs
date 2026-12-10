namespace Hasana.Server;

/// <summary>Where a command writes what it prints, and the clock it reads.</summary>
internal readonly record struct CommandContext(TextWriter Output, TimeProvider Clock);
