using System.Collections.Generic;

namespace Gungun.Onboarding;

/// <summary>One page of the first-run tour: its locale keys, English fallback, glyph and card lane.</summary>
/// <param name="Id">Stable identifier, also used by the tests to pin the step order.</param>
/// <param name="TitleKey">Locale key for the heading.</param>
/// <param name="Title">English heading, the fallback and the thing en-US.json must agree with.</param>
/// <param name="BodyKey">Locale key for the body copy.</param>
/// <param name="Body">English body copy, the fallback and the thing en-US.json must agree with.</param>
/// <param name="Glyph">Segoe glyph shown in the step's tile.</param>
/// <param name="Lane">Index into the four Paper card colours (sage, lilac, butter, sky).</param>
internal sealed record OnboardingStep(
    string Id,
    string TitleKey,
    string Title,
    string BodyKey,
    string Body,
    string Glyph,
    int Lane);

/// <summary>
/// The first-run tour as data plus a cursor. The window only paints <see cref="Current"/> and
/// moves the cursor, so the copy, the step order and the boundaries are testable without a window.
/// </summary>
internal sealed class OnboardingTour
{
    internal static readonly IReadOnlyList<OnboardingStep> Steps = new[]
    {
        new OnboardingStep(
            "welcome",
            "onboarding.welcome-title",
            "Welcome to Gungun",
            "onboarding.welcome-body",
            "Gungun lives at the top edge of your screen and stays out of the way until you need it. Click the notch at the top centre, or press Alt + N, to open the workspace.",
            "\uE946",
            Lane: 0),
        new OnboardingStep(
            "tasks",
            "onboarding.tasks-title",
            "Tasks",
            "onboarding.tasks-body",
            "Type a task in the Tasks card and press Enter. Click the circle beside a task to complete it. Today's list keeps to three things.",
            "\uE73E",
            Lane: 0),
        new OnboardingStep(
            "notepad",
            "onboarding.notepad-title",
            "Focus timer and Notepad",
            "onboarding.notepad-body",
            "Press play on the Focus timer card to start a session. Write notes in the Notepad card: press Ctrl + Enter on a line to turn it into a task.",
            "\uE768",
            Lane: 1),
        new OnboardingStep(
            "calendar",
            "onboarding.calendar-title",
            "Events and settings",
            "onboarding.calendar-body",
            "Link Google Calendar or Microsoft Calendar in Settings to see your day. The gear beside the tabs opens Settings for colours, sounds and shortcuts.",
            "\uE787",
            Lane: 3),
        new OnboardingStep(
            "private",
            "onboarding.private-title",
            "Private by default",
            "onboarding.private-body",
            "Your tasks, notes and settings stay on this PC in an encrypted file. No account is needed.",
            "\uE72E",
            Lane: 2),
    };

    private int _index;

    internal int Index => _index;

    /// <summary>One-based step number for the "Step {current} of {total}" label.</summary>
    internal int Number => _index + 1;

    internal int Count => Steps.Count;

    internal OnboardingStep Current => Steps[_index];

    internal bool IsFirst => _index == 0;

    internal bool IsLast => _index == Steps.Count - 1;

    internal bool CanGoBack => _index > 0;

    /// <summary>Moves forward one step. Returns false when already on the last step.</summary>
    internal bool Next()
    {
        if (IsLast)
        {
            return false;
        }

        _index++;
        return true;
    }

    /// <summary>Moves back one step. Returns false when already on the first step.</summary>
    internal bool Back()
    {
        if (IsFirst)
        {
            return false;
        }

        _index--;
        return true;
    }

    /// <summary>
    /// Whether a launch should show the tour. <c>OnboardingDone</c> is null for a settings file
    /// written before the tour existed; those profiles are marked done at startup, so an upgrade
    /// never opens a welcome meant for a new install.
    /// </summary>
    internal static bool ShouldShow(bool? onboardingDone) => onboardingDone == false;
}
