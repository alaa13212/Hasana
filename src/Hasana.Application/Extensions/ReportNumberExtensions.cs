using Hasana.Application.Reports;

namespace Hasana.Application.Extensions;

/// <summary>What the numbers of a Report count.</summary>
public static class ReportNumberExtensions
{
    extension(ReportNumber number)
    {
        /// <summary>Whether it counts reviews and decisions, and not tasks.</summary>
        public bool IsOfReviews => number is ReportNumber.Asked or ReportNumber.Late or ReportNumber.Answered or ReportNumber.Waiting;
    }
}
