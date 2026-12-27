namespace Hasana.Server.Client.Selecting;

/// <summary>Rows that each have a menu.</summary>
public interface IRowMenus
{
    /// <summary>Shows what can be done to the row at <paramref name="place" />, or to all that are selected when it is one of them.</summary>
    Task ShowMenuAsync(RowMenuPlace place);
}
