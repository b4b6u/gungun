using Gungun.Services.Categories;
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

        Assert.Equal(CategoryRules.MaxNameLength, CategoryRules.NormalizeName(new string('a', 60)).Length);
    }
}
