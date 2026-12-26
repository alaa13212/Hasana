namespace Hasana.Server.Apis.Tests;

/// <summary>Which rows a test, and the server working for it, reads.</summary>
internal enum Reading
{
    /// <summary>Those of other tests too, except where work waits to be done.</summary>
    WithOthers,

    /// <summary>None but those the test added.</summary>
    Own,
}
