using System.Linq.Expressions;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>The ordered items a task list shows for the caller, with how to reach each item's task and the id of the section, or of whatever else groups its rows, it sits in, null when it sits in none.</summary>
internal sealed record TaskRowsSource<TItem>(TaskRowsReader Reader, IQueryable<TItem> Items, Expression<Func<TItem, TaskItem>> Task, Expression<Func<TItem, long?>> SectionId);
