namespace Hasana.Application.RichText;

/// <summary>Ends the parse of a text that takes too much work or is nested too deep.</summary>
internal sealed class TextTooTangledException : Exception;
