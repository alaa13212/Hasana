using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Client.Timelines;

/// <summary>The way a dependency's line takes between two bars, clear of their names, as SVG path data.</summary>
/// <param name="Line">The line, from the blocking task's bar to the blocked task's.</param>
/// <param name="Arrow">The arrowhead at the line's end.</param>
public readonly record struct TimelineRoute(string Line, string Arrow)
{
    /// <summary>How far a line runs straight out of a bar and into one.</summary>
    private const int STUB = 9;

    /// <summary>The radius of a line's corners.</summary>
    private const double CORNER = 4;

    private const int ARROW_LENGTH = 6;
    private const int ARROW_HALF_WIDTH = 4;

    /// <summary>The route <paramref name="type" /> ties between two bars.</summary>
    public static TimelineRoute Between((TimelineBox Blocking, TimelineBox Blocked) bars, DependencyType type)
    {
        bool isFromStart = type is DependencyType.StartToStart or DependencyType.StartToFinish;
        bool isToStart = type is DependencyType.FinishToStart or DependencyType.StartToStart;
        Stop from = new(isFromStart ? bars.Blocking.Ends.Left : bars.Blocking.Ends.Right, bars.Blocking.Middle);
        Stop to = new(isToStart ? bars.Blocked.Ends.Left : bars.Blocked.Ends.Right, bars.Blocked.Middle);
        double leaving = from.X + (isFromStart ? -STUB : STUB);
        double entering = to.X + (isToStart ? -STUB : STUB);
        return new TimelineRoute(PathOf([from, .. Turns(), to]), ArrowOf(to, isToStart));

        IEnumerable<Stop> Turns()
        {
            double nearest = Math.Min(leaving, entering);
            if ((isFromStart || nearest == leaving) && (isToStart || nearest == entering))
                return [new Stop(nearest, from.Y), new Stop(nearest, to.Y)];

            int between = to.Y > from.Y ? bars.Blocked.Top : bars.Blocked.Bottom;
            return [new Stop(leaving, from.Y), new Stop(leaving, between), new Stop(entering, between), new Stop(entering, to.Y)];
        }
    }

    /// <summary>A line through <paramref name="stops" />, each level with or straight above or below the one before, with its corners rounded.</summary>
    private static string PathOf(IReadOnlyList<Stop> stops)
    {
        List<string> parts = [$"M{stops[0]}"];
        for (int index = 1; index < stops.Count - 1; index++)
        {
            Stop corner = stops[index];
            parts.Add($"L{corner.Towards(stops[index - 1])} Q{corner} {corner.Towards(stops[index + 1])}");
        }

        return string.Join(' ', parts.Append($"L{stops[^1]}"));
    }

    private static string ArrowOf(Stop tip, bool isPointingRight)
    {
        double back = tip.X + (isPointingRight ? -ARROW_LENGTH : ARROW_LENGTH);
        return $"M{tip} L{new Stop(back, tip.Y - ARROW_HALF_WIDTH)} L{new Stop(back, tip.Y + ARROW_HALF_WIDTH)} Z";
    }

    /// <summary>A point of the chart, in pixels from its top left corner.</summary>
    private readonly record struct Stop(double X, double Y)
    {
        /// <summary>The point where a corner here starts to bend on the side of <paramref name="other" />, at most half way there.</summary>
        public Stop Towards(Stop other)
        {
            double length = Math.Abs(other.X - X) + Math.Abs(other.Y - Y);
            double part = length == 0 ? 0 : Math.Min(CORNER, length / 2) / length;
            return new Stop(X + (other.X - X) * part, Y + (other.Y - Y) * part);
        }

        public override string ToString() => $"{X.ToInvariantString()} {Y.ToInvariantString()}";
    }
}
