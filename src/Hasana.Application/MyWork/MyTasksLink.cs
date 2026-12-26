using Hasana.Application.Projects;

namespace Hasana.Application.MyWork;

/// <summary>Where My Tasks and the pages under it live.</summary>
public static class MyTasksLink
{
    /// <summary>The path of the caller's My Tasks.</summary>
    public const string PATH = "/my-tasks";

    /// <summary>The path of the page that lists the caller's own Rules.</summary>
    public const string RULES_PATH = $"{PATH}/{ProjectLink.RULES_SEGMENT}";
}
