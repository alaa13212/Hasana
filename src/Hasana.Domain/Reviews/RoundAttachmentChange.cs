using Hasana.Domain.Activity;
using Hasana.Domain.Calendar;

namespace Hasana.Domain.Reviews;

/// <summary>An attachment added to or removed from a deliverable's current round, now in the organisation's calendar.</summary>
public readonly record struct RoundAttachmentChange(ActivityChange Entry, WorkingCalendar Calendar);
