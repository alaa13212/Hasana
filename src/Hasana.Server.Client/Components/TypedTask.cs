using Hasana.Application.People;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Calendar;

namespace Hasana.Server.Client.Components;

/// <summary>What one typed line says of a new task: its name, the person an "@" names and the day the line ends with.</summary>
public sealed record TypedTask(string Name)
{
    /// <summary>Whom the line names; null for nobody.</summary>
    public TypedPerson? Person { get; private init; }

    /// <summary>The day the line ends with; null for none.</summary>
    public TypedDay? Day { get; private init; }

    /// <summary>Who has the task: the person named, or its maker for a day only they may set on their own task; null for nobody.</summary>
    public PersonSummary? Assignee { get; private init; }

    /// <summary>Whether the line ends with a day its maker may not give the task of the person named, which stays in the name.</summary>
    public bool IsDayRefused { get; private init; }

    /// <summary>Reads <paramref name="text" /> as <paramref name="reading" /> allows; the words it is told to keep, and any without which no name is left, stay in the name.</summary>
    public static TypedTask Read(string text, TypedTaskReading reading)
    {
        TypedPerson? person = TypedPerson.Read(text, reading.Reach.People) is { } named && named.Rest.Length > 0 && !reading.Kept.Contains(named.Words) ? named : null;
        string rest = person?.Rest ?? text.Trim();
        PersonSummary? self = reading.Reach.People.FirstOrDefault(someone => someone.Id == reading.MakerId);
        if (reading.Dates?.ReadLast(rest) is not { } day || reading.Kept.Contains(day.Words))
            return new TypedTask(rest) { Person = person, Assignee = person?.Person };

        PersonSummary? assignee = person?.Person ?? (reading.Reach.CanDateAny ? null : self);
        return reading.Reach.CanDateAny || (assignee is not null && assignee.Id == reading.MakerId)
            ? new TypedTask(day.Rest) { Person = person, Day = day, Assignee = assignee }
            : new TypedTask(rest) { Person = person, Assignee = assignee, IsDayRefused = person is not null };
    }

    /// <summary>
    ///     The task <paramref name="maker" /> adds with the line where <paramref name="asked" /> places it. One with an <see cref="QuickAddForm.OwnDueDate" /> is theirs and due then, where
    ///     the line names nobody else and no other day.
    /// </summary>
    public AddedTask AddTo(QuickAddForm asked, SignedInPerson? maker)
    {
        QuickAddForm form = new() { ProjectId = asked.ProjectId, SectionId = asked.SectionId, Name = Name };
        DateOnly? due = Day?.Day ?? asked.OwnDueDate;
        if (asked.OwnDueDate is null || Person is not null)
        {
            (form.AssigneeId, form.DueDate) = (Assignee?.Id, due);
            return new AddedTask(form, Assignee, asked.Name);
        }

        form.OwnDueDate = due;
        return new AddedTask(form, maker is null ? null : PersonSummary.From(maker), asked.Name);
    }
}

/// <summary>What a typed line is read against: whom and with what days its maker may add a task, and who they are.</summary>
/// <param name="Dates">What reads days; null to read none.</param>
/// <param name="Kept">The words the person asked to keep in the name.</param>
public sealed record TypedTaskReading(NewTaskReach Reach, long? MakerId, TypedDates? Dates, IReadOnlySet<string> Kept);
