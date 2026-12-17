namespace Hasana.Domain.Reviews;

/// <summary>Who a Review type asks unless the Author names someone else.</summary>
public enum DefaultReviewer
{
    /// <summary>The person just before the assignee in the Request chain.</summary>
    PersonBefore,

    /// <summary>The team of that person, whose lead or Dispatcher routes it.</summary>
    Team,
}
