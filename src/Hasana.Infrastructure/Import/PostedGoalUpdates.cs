using Hasana.Domain.Calendar;

namespace Hasana.Infrastructure.Import;

/// <summary>The Status updates Asana held of a goal, oldest first, with who their authors and likers are in Hasana, and the calendar their days are read by.</summary>
internal readonly record struct PostedGoalUpdates(IReadOnlyList<PostedStatusUpdate> Posted, StatusUpdatePeople People, WorkingCalendar Calendar);
