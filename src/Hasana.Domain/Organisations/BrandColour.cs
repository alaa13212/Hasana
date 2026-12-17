using System.Globalization;

namespace Hasana.Domain.Organisations;

/// <summary>An opaque sRGB colour of an organisation's branding, written as <c>#rrggbb</c>.</summary>
public readonly record struct BrandColour
{
    /// <summary>The least contrast a brand colour has against the page background of its mode.</summary>
    public const double MIN_CONTRAST = 4.5;

    /// <summary>The characters of <see cref="Hex" />.</summary>
    public const int HEX_LENGTH = 7;

    private const int CHANNEL_MAX = 255;

    /// <summary>What WCAG adds to each relative luminance of a contrast ratio, for light the screen reflects.</summary>
    private const double CONTRAST_FLARE = 0.05;

    private const double RED_LUMINANCE = 0.2126;
    private const double GREEN_LUMINANCE = 0.7152;
    private const double BLUE_LUMINANCE = 0.0722;

    /// <summary>The largest sRGB channel value, from 0 to 1, that is linear.</summary>
    private const double SRGB_LINEAR_LIMIT = 0.04045;

    private const double SRGB_LINEAR_DIVISOR = 12.92;
    private const double SRGB_OFFSET = 0.055;
    private const double SRGB_GAMMA = 2.4;

    private static readonly BrandColour WHITE = new(255, 255, 255);
    private static readonly BrandColour BLACK = new(0, 0, 0);

    /// <summary>The page background of the dark theme in <c>Styles/input.css</c>.</summary>
    private static readonly BrandColour DARK_BACKGROUND = new(0x17, 0x1a, 0x1c);

    public string Hex => string.Create(CultureInfo.InvariantCulture, $"#{Red:x2}{Green:x2}{Blue:x2}");

    private byte Red { get; }

    private byte Green { get; }

    private byte Blue { get; }

    private BrandColour(byte red, byte green, byte blue)
    {
        Red = red;
        Green = green;
        Blue = blue;
    }

    /// <summary>The page background of <paramref name="mode" />.</summary>
    public static BrandColour BackgroundOf(ColourMode mode) => mode == ColourMode.Light ? WHITE : DARK_BACKGROUND;

    /// <summary>The colour <paramref name="text" /> writes as <c>#rrggbb</c>; null for anything else.</summary>
    public static BrandColour? Parse(string? text)
    {
        if (text is null || text.Length != HEX_LENGTH || text[0] != '#' || !text.Skip(1).All(char.IsAsciiHexDigit))
            return null;

        byte[] channels = Convert.FromHexString(text.AsSpan(1));
        return new BrandColour(channels[0], channels[1], channels[2]);
    }

    /// <summary>The WCAG contrast ratio with <paramref name="other" />, from 1 to 21.</summary>
    public double ContrastWith(BrandColour other)
    {
        double own = Luminance();
        double others = other.Luminance();
        return (Math.Max(own, others) + CONTRAST_FLARE) / (Math.Min(own, others) + CONTRAST_FLARE);
    }

    /// <summary>Whether this colour reads against the page background of <paramref name="mode" />.</summary>
    public bool IsReadableIn(ColourMode mode) => ContrastWith(BackgroundOf(mode)) >= MIN_CONTRAST;

    /// <summary>White or the dark background colour, whichever reads better on this colour.</summary>
    public BrandColour TextColour() => ContrastWith(WHITE) >= ContrastWith(DARK_BACKGROUND) ? WHITE : DARK_BACKGROUND;

    /// <summary>
    ///     This colour when it reads in <paramref name="mode" />, else its nearest shade that does: darker for the light mode,
    ///     lighter for the dark one.
    /// </summary>
    public BrandColour ReadableShadeIn(ColourMode mode)
    {
        BrandColour end = mode == ColourMode.Light ? BLACK : WHITE;
        BrandColour shade = this;
        for (int step = 1; !shade.IsReadableIn(mode); step++)
            shade = Mixed(end, step);

        return shade;
    }

    /// <summary>This colour moved <paramref name="step" /> of 255 parts of the way to <paramref name="end" />.</summary>
    private BrandColour Mixed(BrandColour end, int step)
    {
        double share = (double)step / CHANNEL_MAX;
        return new BrandColour(Mix(Red, end.Red), Mix(Green, end.Green), Mix(Blue, end.Blue));

        byte Mix(byte from, byte to) => (byte)Math.Round(from + ((to - from) * share));
    }

    private double Luminance() => (RED_LUMINANCE * Linear(Red)) + (GREEN_LUMINANCE * Linear(Green)) + (BLUE_LUMINANCE * Linear(Blue));

    private static double Linear(byte channel)
    {
        double value = channel / (double)CHANNEL_MAX;
        return value <= SRGB_LINEAR_LIMIT ? value / SRGB_LINEAR_DIVISOR : Math.Pow((value + SRGB_OFFSET) / (1 + SRGB_OFFSET), SRGB_GAMMA);
    }
}
