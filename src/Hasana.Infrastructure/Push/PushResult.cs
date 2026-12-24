namespace Hasana.Infrastructure.Push;

/// <summary>How a push service answered a message.</summary>
internal enum PushResult
{
    /// <summary>It took the message.</summary>
    Taken,

    /// <summary>It no longer knows the device.</summary>
    Gone,

    /// <summary>It could not be reached, did not answer in time, or could not take the message now.</summary>
    Trouble,

    /// <summary>It will never take the message.</summary>
    Refused,
}
