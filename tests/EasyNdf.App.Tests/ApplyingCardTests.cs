using EasyNdf.App.Pages;

namespace EasyNdf.App.Tests;

/// <summary>
/// The Armory's "Applying N mods" card: a read of the mods' values that is done takes it down when it was shown for
/// that read or an older one a newer read replaced, so the card never stays up after the last read is done.
/// </summary>
public sealed class ApplyingCardTests
{
    [Fact]
    public void The_read_the_card_shows_for_ends_it() => Assert.True(UnitsPage.EndsApplyingCard(1, 1));

    [Fact]
    public void A_newer_read_ends_the_card_an_older_replaced_read_left() => Assert.True(UnitsPage.EndsApplyingCard(1, 2));

    [Fact]
    public void An_older_read_does_not_end_a_newer_reads_card() => Assert.False(UnitsPage.EndsApplyingCard(2, 1));

    [Fact]
    public void No_card_shown_has_nothing_to_end() => Assert.False(UnitsPage.EndsApplyingCard(0, 3));
}
