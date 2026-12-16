using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Tasks;

/// <summary>What a caller has already read for task rows: what the person may read and the working day they are read on.</summary>
internal readonly record struct TaskRowsReader(ReadScope Scope, DateOnly Today);
