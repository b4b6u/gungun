namespace Gungun.Settings;

/// <summary>
/// What Windows is currently asking every app to do about effects, kept free of WinUI types so the
/// rules can be tested without a desktop.
/// </summary>
/// <remarks>
/// A floating, translucent bar pinned to the top of the screen is exactly the thing somebody turns
/// "transparency effects" off to escape - and a shell that slides and folds is exactly the thing
/// "reduce motion" exists for. The app ignored both, and high contrast too.
/// </remarks>
public readonly record struct SystemAppearance(
    bool ReduceMotion,
    bool HighContrast,
    bool TransparencyDisabled)
{
    /// <summary>Nothing asked for: the app's own settings decide everything.</summary>
    public static SystemAppearance Default => new(false, false, false);

    /// <summary>
    /// Whether every translucent surface has to be painted solid. High contrast wins outright;
    /// "transparency effects off" removes the see-through the settings were asking for.
    /// </summary>
    public bool ForceOpaque => HighContrast || TransparencyDisabled;

    /// <summary>Whether the app may animate at all, given what the user asked of it.</summary>
    public bool AnimationsAllowed(bool userWantsAnimations) => userWantsAnimations && !ReduceMotion;
}
