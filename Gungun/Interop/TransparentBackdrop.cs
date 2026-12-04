using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Gungun.Interop;

/// <summary>
/// A backdrop that paints nothing, so the window is composited per pixel: only what the XAML actually
/// draws ends up on screen and everything else shows the desktop.
/// </summary>
/// <remarks>
/// The shell needs this because its silhouette does not fill the window: the bites inside the two
/// concave ears, and the margins beside a folded pill, have to be holes. An acrylic or mica backdrop
/// covers the whole window rectangle, which would leave a frosted box exactly where the surface is
/// supposed to dissolve into the bezel.
///
/// Attaching it matters as much as what it does. WinUI puts the window on its alpha-composited path
/// when a backdrop is set - the same path that extends the frame into the client area - and a window
/// that never had one renders its unpainted pixels as black rather than as the desktop. Clearing the
/// backdrop inside <see cref="OnTargetConnected"/> then leaves that path in place with nothing painted
/// over it, which is exactly the hole the silhouette wants.
/// </remarks>
internal sealed class TransparentBackdrop : SystemBackdrop
{
    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);

        // Nothing behind the XAML: the silhouette itself decides where there is surface.
        connectedTarget.SystemBackdrop = null;
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        base.OnTargetDisconnected(disconnectedTarget);
        disconnectedTarget.SystemBackdrop = null;
    }

    /// <summary>
    /// Swallowed on purpose: this backdrop has no configuration to reconfigure.
    /// </summary>
    /// <remarks>
    /// The base implementation forwards the notification to the composition target, and that call
    /// is made from inside a system event handler. When the notification lands while the target is
    /// being re-created - which is exactly what a theme change does - WinRT throws
    /// <see cref="ArgumentException"/> with no managed frame above it, so the dispatcher sees an
    /// unhandled exception: the app logs it and every window stops repainting. Painting nothing
    /// means there is nothing to update here, so not forwarding is the correct behaviour rather
    /// than a way around the exception.
    /// </remarks>
    protected override void OnDefaultSystemBackdropConfigurationChanged(
        ICompositionSupportsSystemBackdrop target, XamlRoot xamlRoot)
    {
        _ = target;
        _ = xamlRoot;
    }
}
