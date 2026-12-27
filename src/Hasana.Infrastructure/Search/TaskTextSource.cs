using Hasana.Application.Search;

namespace Hasana.Infrastructure.Search;

/// <summary>The texts of one place in tasks, and whether they are written in Markdown.</summary>
internal readonly record struct TaskTextSource(SearchPlace Place, IQueryable<TaskText> Texts, bool IsMarkdown);
