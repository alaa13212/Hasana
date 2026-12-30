using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Calendar;

/// <summary>The dates an open picker holds until it closes: the Due date or single date, and the Start date where there is one.</summary>
internal sealed class DatesDraft
{
    private readonly StartDateRoom _startRoom;
    private DateRange _held;
    private TypedBox _startBox;
    private TypedBox _endBox;

    /// <summary>What the draft held before the text now being typed, and what reads that text.</summary>
    private BeforeText? _beforeText;

    /// <summary>The dates as picked and typed so far.</summary>
    public DateRange Dates { get; private set; }

    /// <summary>Whether the Start date has a box.</summary>
    public bool HasStartBox { get; private set; }

    /// <summary>Whether the next day picked is the Start date.</summary>
    public bool IsPickingStart { get; private set; }

    /// <summary>What is wrong with a text typed; null while both are understood.</summary>
    public DateFault? Fault => _startBox.Fault ?? _endBox.Fault;

    /// <summary>Whether the text typed says a Start date that is left out while the task has no assignee.</summary>
    public bool IsStartLeftOut => _endBox.IsStartLeftOut;

    /// <summary>Whether the dates differ from those held.</summary>
    public bool IsChanged => Dates != _held;

    /// <summary>The last day either date can be; null for any.</summary>
    public DateOnly? LastDay { get; init; }

    /// <summary>The last day that can be picked for the date being picked; null for any.</summary>
    public DateOnly? LatestDay => IsPickingStart ? Dates.End ?? LastDay : LastDay;

    /// <summary>A draft of <paramref name="held" />, which can be given a Start date as <paramref name="startRoom" /> says.</summary>
    public DatesDraft(DateRange held, StartDateRoom startRoom)
    {
        _startRoom = startRoom;
        Dates = _held = held;
        HasStartBox = held.Start is not null;
    }

    /// <summary>The text of the Start date's box or the other as typed; null once it is only the date.</summary>
    public string? TextOf(bool isStart) => BoxOf(isStart).Text;

    /// <summary>What is wrong with the text of the Start date's box or the other; null for nothing.</summary>
    public DateFault? FaultOf(bool isStart) => BoxOf(isStart).Fault;

    /// <summary>Whether the dates can be saved: every text is understood, a Start date has its Due date, and a date is there unless <paramref name="canClear" />.</summary>
    public bool CanSave(bool canClear) => Fault is null && (Dates.End is not null || (Dates.Start is null && canClear));

    /// <summary>Takes over what changed of the dates held, but for what the person changed.</summary>
    public void Follow(DateRange held)
    {
        if (held == _held)
            return;

        DateRange dates = _beforeText?.Dates ?? Dates;
        DateRange followed = new(dates.Start == _held.Start ? held.Start : dates.Start, dates.End == _held.End ? held.End : dates.End);
        _held = held;
        if (_beforeText is { } before)
        {
            _beforeText = before with { Dates = followed, HasStartBox = before.HasStartBox || followed.Start is not null };
            ReadText(TextOf(IsPickingStart)!);
            return;
        }

        Dates = followed;
        HasStartBox = HasStartBox || followed.Start is not null;
    }

    /// <summary>Makes the next day picked the Start date or the other, whose box shows its date unless its text is not understood.</summary>
    public void TurnTo(bool isStart)
    {
        if (isStart == IsPickingStart)
            return;

        IsPickingStart = isStart;
        EndText();
    }

    /// <summary>Opens the box of the Start date and picks it next.</summary>
    public void AddStart()
    {
        HasStartBox = true;
        TurnTo(true);
    }

    /// <summary>Takes the Start date and its box away and keeps the other date.</summary>
    public void RemoveStart()
    {
        TurnTo(false);
        EndText();
        _startBox = new TypedBox();
        Dates = Dates with { Start = null };
        HasStartBox = false;
    }

    /// <summary>The dates once <paramref name="day" /> is picked; a Due date before the Start date takes it back with it.</summary>
    public DateRange With(DateOnly day)
    {
        if (IsPickingStart)
            return Dates with { Start = day };

        DateOnly? start = Dates.Start;
        if (day < start)
            start = Dates.End is { } end ? start.Value.AddDays(day.DayNumber - end.DayNumber) : day;

        return new DateRange(start, day);
    }

    /// <summary>Picks <paramref name="day" /> and turns to the date still missing, from the Start date always to the other.</summary>
    public void Pick(DateOnly day)
    {
        if (day > LatestDay)
            return;

        Dates = With(day);
        BoxOf(IsPickingStart) = new TypedBox();
        EndText();
        TurnTo(!IsPickingStart && HasStartBox && Dates.Start is null);
    }

    /// <summary>Takes <paramref name="text" /> as all that is typed in the box being picked, a range too where there can be a Start date, or could with an assignee; one not understood leaves the dates as they were before it.</summary>
    public void Type(string text, TypedDates reader)
    {
        _beforeText ??= new BeforeText(Dates, HasStartBox, reader);
        ReadText(text);
    }

    /// <summary>Sets the dates to those before the text being typed, changed as <paramref name="text" /> says.</summary>
    private void ReadText(string text)
    {
        BeforeText before = _beforeText!.Value;
        Dates = before.Dates;
        HasStartBox = before.HasStartBox;
        BoxOf(IsPickingStart) = IsPickingStart ? new TypedBox(text, TypeStart(text, before.Reader)) : TypeEnd(text, before.Reader);
    }

    private DateFault? TypeStart(string text, TypedDates reader)
    {
        DateOnly? day = string.IsNullOrWhiteSpace(text) ? null : reader.ReadStart(text, Dates.End);
        if (day is null && !string.IsNullOrWhiteSpace(text))
            return DateFault.NotUnderstood;

        if (day > Dates.End)
            return DateFault.AfterDueDate;

        Dates = Dates with { Start = day };
        return null;
    }

    private TypedBox TypeEnd(string text, TypedDates reader)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            Dates = Dates with { End = null };
            return new TypedBox(text);
        }

        if (reader.Read(text) is not { End: { } end } typed || (typed.Start is not null && _startRoom == StartDateRoom.None))
            return new TypedBox(text, DateFault.NotUnderstood);

        if (end > LastDay)
            return new TypedBox(text, DateFault.AfterToday);

        if (typed.Start is null || _startRoom == StartDateRoom.NeedsAssignee)
        {
            Dates = With(end);
            return new TypedBox(text) { IsStartLeftOut = typed.Start is not null };
        }

        _startBox = new TypedBox();
        Dates = typed;
        HasStartBox = true;
        return new TypedBox(text);
    }

    /// <summary>Settles the text typed last, whose box shows its date again if it was understood.</summary>
    private void EndText()
    {
        _beforeText = null;
        if (_startBox.Fault is null)
            _startBox = new TypedBox();

        if (_endBox.Fault is null)
            _endBox = new TypedBox();
    }

    private ref TypedBox BoxOf(bool isStart) => ref isStart ? ref _startBox : ref _endBox;

    /// <summary>The dates before a text is typed, whether the Start date had a box, and what reads the text.</summary>
    private readonly record struct BeforeText(DateRange Dates, bool HasStartBox, TypedDates Reader);

    /// <summary>The text typed in a box and what is wrong with it.</summary>
    private readonly record struct TypedBox(string? Text, DateFault? Fault = null)
    {
        /// <summary>Whether the text says a Start date that is left out.</summary>
        public bool IsStartLeftOut { get; init; }
    }
}
