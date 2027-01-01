using Hasana.Application.Projects;

namespace Hasana.Server.Client.Components;

/// <summary>The page of a project whose Filter menu says how many tasks it would show with each value.</summary>
/// <param name="IsRead">Whether the page's read of what it asks for was answered, its filter as <paramref name="Filter" /> writes it.</param>
/// <param name="Filter">The filter as the page's address writes it; null for none.</param>
public sealed record CountedPage(ProjectQuery Query, bool IsRead, string? Filter);
