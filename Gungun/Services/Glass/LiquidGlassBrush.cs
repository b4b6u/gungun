using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

// XamlCompositionBrushBase already supplies FallbackColor; this brush adds Enabled and Clarity.

namespace Gungun.Services.Glass;

/// <summary>
/// The live backdrop under the glass: one platform composition brush, no shader, no render loop.
///
/// Windows composites this brush in DWM, which is the only place a WinUI window can read the desktop
/// behind itself. It costs nothing while idle (there is no tick, no timer and no per-frame work), it
/// stops existing the moment the brush is disabled, and when the platform cannot give us a backdrop
/// brush it degrades to a flat colour - the shell veil then carries the look on its own.
///
/// The refraction - rim, speculars, dispersion, absorption - is not in this brush. A DWM composited
/// brush cannot run a pixel shader over the host backdrop (see docs/GLASS.md), so the optics are
/// applied by the layers above it: AppTheme feeds the palette into the card gradients and the veil,
/// and MainWindow drives the lagged catchlight. That is also what keeps the whole look inside the
/// single repaint path.
/// </summary>
public sealed class LiquidGlassBrush : XamlCompositionBrushBase
{
    /// <summary>When false the brush paints <see cref="FallbackColor"/> and composites nothing.</summary>
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.Register(
        nameof(Enabled),
        typeof(bool),
        typeof(LiquidGlassBrush),
        new PropertyMetadata(true, OnSurfaceChanged));

    /// <summary>
    /// 0-1, the same clarity the cards use. Only read on the fallback path, where it decides how much
    /// of the desktop still shows through the flat tint; on the backdrop path DWM owns the blur.
    /// </summary>
    public static readonly DependencyProperty ClarityProperty = DependencyProperty.Register(
        nameof(Clarity),
        typeof(double),
        typeof(LiquidGlassBrush),
        new PropertyMetadata(0.55, OnSurfaceChanged));

    /// <summary>
    /// True only while the window that hosts this brush is actually on screen. A composition backdrop
    /// cannot be committed for a hidden or cloaked window: XAML does not surface that failure, the
    /// compositor fails fast with E_INVALIDARG and the process dies. Gungun starts hidden and hides
    /// again after every collapse, so the backdrop is built only between Show and Hide and the flat
    /// tint covers every other moment.
    /// </summary>
    public static readonly DependencyProperty LiveProperty = DependencyProperty.Register(
        nameof(Live),
        typeof(bool),
        typeof(LiquidGlassBrush),
        new PropertyMetadata(false, OnSurfaceChanged));

    private Compositor? _compositor;

    public bool Enabled
    {
        get => (bool)GetValue(EnabledProperty);
        set => SetValue(EnabledProperty, value);
    }

    public double Clarity
    {
        get => (double)GetValue(ClarityProperty);
        set => SetValue(ClarityProperty, value);
    }

    /// <summary>Whether the hosting window is on screen. Never true while the app is hidden.</summary>
    public bool Live
    {
        get => (bool)GetValue(LiveProperty);
        set => SetValue(LiveProperty, value);
    }

    protected override void OnConnected()
    {
        try
        {
            _compositor ??= CompositionTarget.GetCompositorForCurrentThread();
            CompositionBrush = BuildBrush();
        }
        catch (Exception ex)
        {
            // No compositor (wrong thread, or a session Windows has torn down): leave the brush
            // empty. The veil above it is opaque, so the shell still renders correctly.
            AppLogger.Log("The glass backdrop could not be created", ex);
            CompositionBrush = null;
        }
    }

    protected override void OnDisconnected()
    {
        CompositionBrush = null;
    }

    private static void OnSurfaceChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is LiquidGlassBrush brush && brush._compositor is not null)
        {
            try
            {
                brush.CompositionBrush = brush.BuildBrush();
            }
            catch (Exception ex)
            {
                AppLogger.Log("The glass backdrop could not be rebuilt", ex);
            }
        }
    }

    private CompositionBrush BuildBrush()
    {
        var compositor = _compositor ?? throw new InvalidOperationException("No compositor.");

        if (!Enabled || !Live)
        {
            return compositor.CreateColorBrush(FallbackColor);
        }

        try
        {
            // The composition backdrop: whatever the system has already composited behind this
            // visual, blurred at the system radius. WinUI 3 exposes no host-backdrop brush on the
            // Microsoft.UI.Composition compositor, so this is the closest supported call.
            return compositor.CreateBackdropBrush();
        }
        catch (Exception ex)
        {
            // Older shells and some remote/virtual adapters have no backdrop support.
            AppLogger.Log("Backdrop unavailable; using the flat glass tint", ex);
            var alpha = (byte)Math.Clamp(Math.Round(0xB4 + (0xFF - 0xB4) * (1 - Clarity)), 0xB4, 0xFF);
            return compositor.CreateColorBrush(Color.FromArgb(alpha, FallbackColor.R, FallbackColor.G, FallbackColor.B));
        }
    }
}
