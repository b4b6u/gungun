using Windows.UI;

namespace Gungun.Services;

/// <summary>Bridges palette tokens into WinUI colours, keeping the maths project WinUI-free.</summary>
internal static class ThemeColorExtensions
{
    internal static Color ToColor(this Settings.ThemeColor color) =>
        Color.FromArgb(color.A, color.R, color.G, color.B);
}
