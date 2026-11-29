using AlbionDpsMeter.Core.Meter;

namespace AlbionDpsMeter.Core.Tests;

public class SeriesSlotsTests
{
    [Fact]
    public void Slots_follow_the_player_not_the_rank()
    {
        var slots = new SeriesSlots();
        var first = slots.Assign(new[] { "Nico", "Alice", "Bob" });
        Assert.Equal(0, first["Nico"]);
        Assert.Equal(1, first["Alice"]);
        Assert.Equal(2, first["Bob"]);

        // Bob passe devant : il garde sa couleur ; un nouveau prend la suivante.
        var second = slots.Assign(new[] { "Bob", "Nico", "Chloé", "Alice" });
        Assert.Equal(2, second["Bob"]);
        Assert.Equal(0, second["Nico"]);
        Assert.Equal(1, second["Alice"]);
        Assert.Equal(3, second["Chloé"]);
    }

    [Fact]
    public void Full_palette_gives_no_slot_until_cleared()
    {
        var slots = new SeriesSlots(capacity: 2);
        var result = slots.Assign(new[] { "A", "B", "C" });
        Assert.Equal(0, result["A"]);
        Assert.Equal(1, result["B"]);
        Assert.Null(result["C"]);

        slots.Clear();
        Assert.Equal(0, slots.Assign(new[] { "C" })["C"]);
    }
}
