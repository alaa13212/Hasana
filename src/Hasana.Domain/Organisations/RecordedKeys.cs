namespace Hasana.Domain.Organisations;

/// <summary>What the change list says of keys to an outside service, never the keys themselves.</summary>
public enum RecordedKeys
{
    /// <summary>There were none.</summary>
    None,

    /// <summary>There were some.</summary>
    Set,

    /// <summary>Others came in place of those before.</summary>
    Replaced,
}
