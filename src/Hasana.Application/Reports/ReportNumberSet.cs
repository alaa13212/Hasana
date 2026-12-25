namespace Hasana.Application.Reports;

/// <summary>Some numbers of a Report, equal to any other set of the same ones.</summary>
/// <param name="Bits">One bit for each number held, at the place its value tells.</param>
public readonly record struct ReportNumberSet(int Bits)
{
    /// <summary>The set of <paramref name="numbers" />.</summary>
    public static ReportNumberSet Of(params IEnumerable<ReportNumber> numbers) => new(numbers.Aggregate(0, (bits, number) => bits | BitOf(number)));

    /// <summary>The numbers <paramref name="isHeld" /> tells to hold.</summary>
    public static ReportNumberSet Where(Func<ReportNumber, bool> isHeld) => Of(Enum.GetValues<ReportNumber>().Where(isHeld));

    /// <summary>Whether <paramref name="number" /> is among them.</summary>
    public bool Holds(ReportNumber number) => (Bits & BitOf(number)) != 0;

    private static int BitOf(ReportNumber number) => 1 << (int)number;
}
