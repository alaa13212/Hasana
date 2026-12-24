using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>The events of the page that <c>Hasana.Server.Client.lib.module.js</c> adds to those Blazor knows.</summary>
[EventHandler("onmenutoggle", typeof(MenuToggleEventArgs), true, true)]
public static class EventHandlers;
