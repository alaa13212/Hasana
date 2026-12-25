namespace Hasana.Server.Client.Extensions;

/// <summary>Which number of which Report a list is of: the Report it is from, such as "From the report on Product:", empty for one that cannot be told, and the number, such as "Late reviews".</summary>
public readonly record struct ReportNumberWords(string Source, string Number)
{
    /// <summary>Both as one line.</summary>
    public string Whole => Source.Length == 0 ? Number : $"{Source} {Number}";
}
