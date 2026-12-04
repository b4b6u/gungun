using System;
using System.Linq;
using Gungun.Wrap;
using Xunit;

namespace Gungun.Tests;

public sealed class TomorrowBlockTests
{
    private static readonly DateTime Tomorrow = new(2026, 11, 20);

    [Fact]
    public void ABlockStartsWhereItIsTold()
    {
        var block = new TomorrowBlock(Tomorrow.AddHours(9).AddMinutes(15), 30);

        Assert.Equal(Tomorrow.AddHours(9).AddMinutes(15), block.Start);
        Assert.Equal("9:15 AM", block.StartLabel);
        Assert.Equal("9:15 AM – 9:45 AM", block.RangeLabel);
        Assert.Equal("30 min", block.LengthLabel);
    }

    [Fact]
    public void StartsSnapToTheQuarterHour()
    {
        var block = new TomorrowBlock(Tomorrow.AddHours(9).AddMinutes(7), 30);

        Assert.Equal(Tomorrow.AddHours(9), block.Start);

        block.MoveTo(Tomorrow.AddHours(14).AddMinutes(52));
        Assert.Equal(Tomorrow.AddHours(14).AddMinutes(45), block.Start);
    }

    [Fact]
    public void LengthsStayBetweenACQuarterHourAndTwoHours()
    {
        Assert.Equal(15, new TomorrowBlock(Tomorrow.AddHours(9), 1).Minutes);
        Assert.Equal(120, new TomorrowBlock(Tomorrow.AddHours(9), 500).Minutes);

        // Anything in between is rounded to a quarter hour, the same steps the picker offers.
        Assert.Equal(45, new TomorrowBlock(Tomorrow.AddHours(9), 47).Minutes);
        Assert.Contains(new TomorrowBlock(Tomorrow.AddHours(9), 35).Minutes, TomorrowBlock.Lengths);
    }

    [Fact]
    public void ADragKeepsTheWholeBlockOnTheRuler()
    {
        var block = new TomorrowBlock(Tomorrow.AddHours(9), 60);

        block.MoveToMinutes(0);
        Assert.Equal(Tomorrow.AddHours(6), block.Start);

        // 22:00 is the end of the ruler, so a one-hour block cannot start after 21:00.
        block.MoveToMinutes(23 * 60);
        Assert.Equal(Tomorrow.AddHours(21), block.Start);
        Assert.Equal(Tomorrow.AddHours(22), block.End);
    }

    [Fact]
    public void DraggingKeepsTheDayItWasPlannedFor()
    {
        var block = new TomorrowBlock(Tomorrow.AddHours(9), 30);
        block.MoveToMinutes(10 * 60);

        Assert.Equal(Tomorrow.Date, block.Start.Date);
    }

    [Fact]
    public void ThePickerSlotsRunFromSixToTenWithAQuarterHourStep()
    {
        var slots = TomorrowBlock.Slots();

        Assert.Equal(65, slots.Count);
        Assert.Equal("6:00 AM", slots[0]);
        Assert.Equal("10:00 PM", slots[^1]);

        // The index is what a ComboBox selection means, so it round-trips.
        foreach (var minutes in new[] { 6 * 60, 9 * 60 + 15, 13 * 60 + 45, 22 * 60 })
        {
            var at = Tomorrow.AddMinutes(minutes);
            Assert.Equal(at, Tomorrow.AddMinutes(TomorrowBlock.DayStartMinutes + (TomorrowBlock.SlotIndex(at) * 15)));
        }
    }

    [Fact]
    public void DefaultBlocksStackBehindNine()
    {
        Assert.Equal(Tomorrow.AddHours(9), TomorrowBlock.Default(Tomorrow, 0, 30).Start);
        Assert.Equal(Tomorrow.AddHours(10), TomorrowBlock.Default(Tomorrow, 1, 30).Start);
    }
}
