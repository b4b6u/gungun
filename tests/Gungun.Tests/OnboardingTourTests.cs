using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Gungun.Onboarding;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The first-run tour: step order, cursor boundaries, the show-once rule and the copy that the
/// locale files have to agree with. The window itself only paints the current step.
/// </summary>
public sealed class OnboardingTourTests
{
    [Fact]
    public void TheTourHasTheAgreedStepsInOrder()
    {
        Assert.Equal(
            new[] { "welcome", "tasks", "notepad", "calendar", "private" },
            new[] { OnboardingTour.Steps[0].Id, OnboardingTour.Steps[1].Id, OnboardingTour.Steps[2].Id, OnboardingTour.Steps[3].Id, OnboardingTour.Steps[4].Id });
        Assert.Equal(5, OnboardingTour.Steps.Count);
    }

    [Fact]
    public void AFreshTourStartsOnTheWelcomeStep()
    {
        var tour = new OnboardingTour();

        Assert.Equal(1, tour.Number);
        Assert.Equal(5, tour.Count);
        Assert.Equal("welcome", tour.Current.Id);
        Assert.True(tour.IsFirst);
        Assert.False(tour.IsLast);
        Assert.False(tour.CanGoBack);
        Assert.False(tour.Back());
        Assert.Equal("welcome", tour.Current.Id);
    }

    [Fact]
    public void NextWalksEveryStepAndStopsOnTheLast()
    {
        var tour = new OnboardingTour();
        var seen = new List<string> { tour.Current.Id };

        while (tour.Next())
        {
            seen.Add(tour.Current.Id);
        }

        Assert.Equal(new[] { "welcome", "tasks", "notepad", "calendar", "private" }, seen);
        Assert.True(tour.IsLast);
        Assert.Equal(5, tour.Number);
        Assert.False(tour.Next());
        Assert.Equal("private", tour.Current.Id);
    }

    [Fact]
    public void BackReturnsToThePreviousStep()
    {
        var tour = new OnboardingTour();
        tour.Next();
        tour.Next();

        Assert.Equal(3, tour.Number);
        Assert.True(tour.Back());
        Assert.Equal("tasks", tour.Current.Id);
        Assert.True(tour.Back());
        Assert.Equal("welcome", tour.Current.Id);
        Assert.False(tour.Back());
    }

    [Fact]
    public void TheTourOnlyShowsForAProfileThatHasNotSeenIt()
    {
        Assert.True(OnboardingTour.ShouldShow(onboardingDone: false));
        Assert.False(OnboardingTour.ShouldShow(onboardingDone: true));

        // Null means the settings file was written before the tour existed: an upgrade.
        Assert.False(OnboardingTour.ShouldShow(onboardingDone: null));
    }

    [Fact]
    public void EveryStepCarriesALocaleKeyAndItsEnglishFallback()
    {
        var english = ReadEnglish();
        var keys = new HashSet<string>();

        foreach (var step in OnboardingTour.Steps)
        {
            Assert.True(keys.Add(step.TitleKey), $"duplicate title key {step.TitleKey}");
            Assert.True(keys.Add(step.BodyKey), $"duplicate body key {step.BodyKey}");

            Assert.True(english.TryGetValue(step.TitleKey, out var title), $"missing key {step.TitleKey}");
            Assert.Equal(title, step.Title);

            Assert.True(english.TryGetValue(step.BodyKey, out var body), $"missing key {step.BodyKey}");
            Assert.Equal(body, step.Body);
        }
    }

    private static Dictionary<string, string> ReadEnglish()
    {
        var directory = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Gungun", "Gungun.csproj")))
        {
            directory = directory.Parent;
        }

        Assert.True(directory is not null, "Could not find the repository root above the test output.");
        var path = Path.Combine(directory!.FullName, "locales", "en-US.json");

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var values = new Dictionary<string, string>();
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.String)
            {
                values[property.Name] = property.Value.GetString() ?? string.Empty;
            }
        }

        return values;
    }
}
