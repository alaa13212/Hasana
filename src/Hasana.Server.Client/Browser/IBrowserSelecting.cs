using Hasana.Server.Client.Selecting;

namespace Hasana.Server.Client.Browser;

/// <summary>The browser's mouse, as it selects rows.</summary>
public interface IBrowserSelecting
{
    /// <summary>
    ///     Tells <paramref name="rows" /> of a click with Ctrl, or Cmd on a Mac, or with Shift on a row or its name, which then opens nothing, and of
    ///     a plain click there while rows are marked. A finger never selects.
    ///     A right click on a row asks for its menu, unless it lands on a link or a field, or Shift is held.
    /// </summary>
    Task<IRowMarks> ListenAsync(ISelectableRows rows);
}
