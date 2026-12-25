using Hasana.Domain.Calendar;

namespace Hasana.Infrastructure.Import;

/// <summary>The Status updates Asana held of a goal, oldest first, with the ids of the people their authors and likers are, by their Asana ids, and the calendar their days are read by.</summary>
internal readonly record struct GoalStatusUpdates(IReadOnlyList<PostedStatusUpdate> Posted, IReadOnlyDictionary<string, long> People, WorkingCalendar Calendar);
