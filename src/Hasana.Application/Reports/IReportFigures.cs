namespace Hasana.Application.Reports;

/// <summary>Figures of a Report whose numbers open lists of what they count.</summary>
public interface IReportFigures
{
    /// <summary>The numbers that count something the reader may see listed.</summary>
    ReportNumberSet Listed { get; }
}
