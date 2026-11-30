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

    [Fact]
    public void Full_palette_reuses_the_slot_of_an_absent_player()
    {
        // Après 8 joueurs vus dans la session, un nouveau combat doit encore avoir ses courbes.
        var slots = new SeriesSlots(capacity: 2);
        slots.Assign(new[] { "A", "B" });

        var next = slots.Assign(new[] { "B", "C" });
        Assert.Equal(1, next["B"]);
        Assert.Equal(0, next["C"]); // place de A, absent

        Assert.Equal(1, slots.Assign(new[] { "B" })["B"]); // B garde la sienne
    }
}
