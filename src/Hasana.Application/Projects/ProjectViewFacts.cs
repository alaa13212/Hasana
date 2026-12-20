using Hasana.Application.Sections;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What a project's List or Board view adds to the project: the caller's right to change it and pin, the query, the completion filter and window it used, and its sections.</summary>
public sealed record ProjectViewFacts(bool CanEdit, bool IsPinned, ProjectQuery Query, TaskFilter Filter, int WindowDays, IReadOnlyList<SectionView> Sections);
