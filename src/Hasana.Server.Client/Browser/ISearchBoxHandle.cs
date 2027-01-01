namespace Hasana.Server.Client.Browser;

/// <summary>The search box of the page in the browser, until it is disposed.</summary>
public interface ISearchBoxHandle : IAsyncDisposable
{
    /// <summary>Puts the cursor in the field, with the box above every open dialog.</summary>
    Task EnterAsync();

    /// <summary>Puts the box back in the page and the focus back where it was before the field, unless the person moved it elsewhere.</summary>
    Task LeaveAsync();

    /// <summary>Puts the box back in the page, closes every dialog and takes focus off what was being written, which saves it where leaving it does; the cursor stays in the field when it is there.</summary>
    Task SettleAsync();
}
