namespace Hasana.Application.Agents.Tools;

/// <summary>Marks an argument, or a part of one, that a tool always refuses to go without, although its type lets it be left out.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class NeededAttribute : Attribute;
