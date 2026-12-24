namespace Hasana.Server.Client.Reports;

/// <summary>The marks up the side of a chart: <paramref name="Steps" /> of them above 0, each <paramref name="Step" /> apart.</summary>
public sealed record ChartScale(double Step, int Steps)
{
    /// <summary>The whole, in percent.</summary>
    public const int WHOLE = 100;

    private const int MOST_STEPS = 5;
    private const int BASE = 10;

    private static readonly int[] ROUND_STEPS = [1, 2, 5, BASE];

    /// <summary>The value at the top.</summary>
    public double Top => Step * Steps;

    /// <summary>The values marked, from 0 up.</summary>
    public IEnumerable<double> Marks => Enumerable.Range(0, Steps + 1).Select(mark => mark * Step);

    /// <summary>A scale of round steps no smaller than <paramref name="leastStep" /> that <paramref name="highest" /> fits under.</summary>
    public static ChartScale UpTo(double highest, double leastStep)
    {
        double wanted = Math.Max(highest / MOST_STEPS, leastStep);
        double power = Math.Pow(BASE, Math.Floor(Math.Log10(wanted)));
        double step = ROUND_STEPS.Select(round => round * power).First(round => round >= wanted || round >= BASE * power);
        return new ChartScale(step, Math.Max(1, (int)Math.Ceiling(highest / step)));
    }

    /// <summary>The style that hands <paramref name="percent" /> to a mark as its <c>--share</c>.</summary>
    public static string ShareStyle(double percent) => FormattableString.Invariant($"--share: {percent:0.##}%");

    /// <summary>How far up the chart <paramref name="value" /> stands, in percent.</summary>
    public double PercentOf(double value) => value / Top * WHOLE;
}
