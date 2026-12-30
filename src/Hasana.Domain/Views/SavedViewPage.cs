namespace Hasana.Domain.Views;

/// <summary>A page whose layout, filter, sort, grouping and shown Tags and Custom fields can be saved as a default.</summary>
public enum SavedViewPage
{
    /// <summary>A project's List, Board, Timeline and Calendar views; the default is shared by everyone who reads the project.</summary>
    Project,

    /// <summary>A team's Intake page; the default is shared by everyone who opens it.</summary>
    Intake,

    /// <summary>A team's calendar; the default is shared by everyone who opens it.</summary>
    TeamCalendar,

    /// <summary>The member's own My Tasks page; the default is theirs alone.</summary>
    MyTasks,

    /// <summary>The member's own Inbox, whose default is the queue it opens on.</summary>
    Inbox,
}
