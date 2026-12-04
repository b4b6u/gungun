using Gungun.Pro.Categories;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// Categories are unlimited for everyone; these tests guard that rule and name normalisation.
/// </summary>
public sealed class CategoryRulesTests
{
    [Fact]
    public void CategoriesAreUnlimited()
    {
        Assert.True(CategoryRules.CanAdd(0));
        Assert.True(CategoryRules.CanAdd(3));
        Assert.True(CategoryRules.CanAdd(40));
        Assert.False(CategoryRules.IsAtLimit(3));
        Assert.False(CategoryRules.IsAtLimit(40));
    }

    [Fact]
    public void TheSummaryReportsTheCount()
    {
        Assert.Equal("You have 1 categories.", CategoryRules.LimitMessage(1));
        Assert.Equal("You have 6 categories.", CategoryRules.LimitMessage(6));
    }

    [Fact]
    public void NamesAreTrimmedCollapsedAndClamped()
    {
        Assert.Equal("Deep work", CategoryRules.NormalizeName("  Deep   work  "));
        Assert.Equal(string.Empty, CategoryRules.NormalizeName("   "));
        Assert.Equal(string.Empty, CategoryRules.NormalizeName(null));

        var longName = CategoryRules.NormalizeName(new string('a', 60));
        Assert.Equal(CategoryRules.MaxNameLength, longName.Length);
    }

    [Fact]
    public void ANewCategoryTakesTheFirstFreeTone()
    {
        Assert.Equal(0, CategoryRules.NextColour(Array.Empty<int>()));
        Assert.Equal(1, CategoryRules.NextColour(new[] { 0 }));
        Assert.Equal(2, CategoryRules.NextColour(new[] { 1, 0 }));

        // Every tone taken: reuse one rather than writing an index no chip knows how to paint.
        var all = Enumerable.Range(0, CategoryRules.ToneCount).ToArray();
        Assert.InRange(CategoryRules.NextColour(all), 0, CategoryRules.ToneCount - 1);
    }
}
