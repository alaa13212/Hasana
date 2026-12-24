namespace Hasana.Server.Client.Reports;

/// <summary>The marks up the side of a chart: <paramref name="Steps" /> of them above <paramref name="Bottom" />, each <paramref name="Step" /> apart.</summary>
public sealed record ChartScale(double Step, int Steps, double Bottom = 0)
{
    /// <summary>The whole, in percent.</summary>
    public const int WHOLE = 100;

    private const int MOST_STEPS = 5;
    private const int BASE = 10;

    /// <summary>The smallest step as a share of the furthest value, below which marks run together.</summary>
    private const double LEAST_SHARE = 1e-12;

    private static readonly int[] ROUND_STEPS = [1, 2, 5, BASE];

    /// <summary>The value at the top.</summary>
    public double Top => Bottom + Step * Steps;

    /// <summary>The values marked, from the bottom up.</summary>
    public IEnumerable<double> Marks => Enumerable.Range(0, Steps + 1).Select(mark => Bottom + mark * Step);

    /// <summary>A scale of round steps no smaller than <paramref name="leastStep" /> that <paramref name="highest" /> fits under.</summary>
    public static ChartScale UpTo(double highest, double leastStep)
    {
        double step = RoundStep(Math.Max(highest / MOST_STEPS, leastStep));
        return new ChartScale(step, Math.Max(1, (int)Math.Ceiling(highest / step)));
    }

    /// <summary>A scale of round steps that <paramref name="lowest" /> and <paramref name="highest" />, which differ, both fit on, not begun at 0.</summary>
    public static ChartScale Between(double lowest, double highest)
    {
        double step = RoundStep(Math.Max((highest - lowest) / MOST_STEPS, Math.Max(Math.Abs(lowest), Math.Abs(highest)) * LEAST_SHARE));
        double bottom = Math.Floor(lowest / step);
        return new ChartScale(step, Math.Max(1, (int)(Math.Ceiling(highest / step) - bottom)), bottom * step);
    }

    /// <summary>The style that hands <paramref name="percent" /> to a mark as its <c>--share</c>.</summary>
    public static string ShareStyle(double percent) => FormattableString.Invariant($"--share: {percent:0.##}%");

    /// <summary>How far up the chart <paramref name="value" /> stands, in percent.</summary>
    public double PercentOf(double value) => (value - Bottom) / (Top - Bottom) * WHOLE;

    /// <summary>The smallest round step that is at least <paramref name="wanted" />.</summary>
    private static double RoundStep(double wanted)
    {
        double power = Math.Pow(BASE, Math.Floor(Math.Log10(wanted)));
        return ROUND_STEPS.Select(round => round * power).First(round => round >= wanted || round >= BASE * power);
    }
}
