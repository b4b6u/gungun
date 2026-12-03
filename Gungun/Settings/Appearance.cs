namespace Gungun.Settings;

/// <summary>
/// Everything that decides how the app looks, in one value. Built from <see cref="WorkspaceSettings"/>
/// and handed to the single repaint path (<c>AppTheme.Apply</c>), so a settings change and a live
/// preview cannot disagree about what the app should look like.
/// </summary>
public readonly record struct Appearance(
    string Theme,
    string CardStyle,
    int Clarity,
    bool Outlines,
    bool Interactive)
{
    /// <summary>Clarity is stored 0-100 in settings and used 0-1 by the optic model.</summary>
    public double ClarityFraction => Math.Clamp(Clarity, 0, 100) / 100.0;

    public bool IsLiquid => string.Equals(CardStyle, CardStyles.Liquid, StringComparison.Ordinal);

    public static Appearance Factory => new(ThemeIds.Default, CardStyles.Default, 55, true, true);

    public static Appearance From(WorkspaceSettings settings) =>
        new(
            ThemeIds.Normalize(settings.Theme),
            CardStyles.Normalize(settings.CardStyle),
            Math.Clamp(settings.GlassClarity, 0, 100),
            settings.GlassOutlines,
            settings.GlassInteractive);
}
