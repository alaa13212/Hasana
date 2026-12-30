using Microsoft.AspNetCore.Components.Web;

namespace Hasana.Server.Client.Extensions;

internal static class MouseEventArgsExtensions
{
    extension(MouseEventArgs click)
    {
        /// <summary>Whether no key was held that has the browser open a link elsewhere or save it.</summary>
        public bool IsPlain() => click is { CtrlKey: false, MetaKey: false, ShiftKey: false, AltKey: false };
    }
}
