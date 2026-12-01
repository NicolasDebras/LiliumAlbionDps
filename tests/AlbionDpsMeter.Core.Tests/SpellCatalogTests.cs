using AlbionDpsMeter.Core.Albion;
using AlbionDpsMeter.Core.Meter;

namespace AlbionDpsMeter.Core.Tests;

public class SpellCatalogTests
{
    private const string SpellsXml = """
        <spells xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
          <!-- commentaire -->
          <colortag tag="[dmg]" colorformat="[b]" />
          <passivespell uniquename="PASSIVE_A" />
          <activespell uniquename="FIREBALL" namelocatag="@SPELLS_FIRE_CUSTOM">
            <activespell uniquename="NESTED_IGNORED" />
          </activespell>
          <togglespell uniquename="TOGGLE_B" />
          <passivespell uniquename="NO_NAME" />
        </spells>
        """;

    private const string LocalizationXml = """
        <?xml version="1.0"?>
        <tmx version="1.4">
          <body>
            <tu tuid="@OTHER"><tuv xml:lang="FR-FR"><seg>Autre</seg></tuv></tu>
            <tu tuid="@SPELLS_PASSIVE_A">
              <tuv xml:lang="EN-US"><seg>Passive A</seg></tuv>
              <tuv xml:lang="FR-FR"><seg>Passif A</seg></tuv>
            </tu>
            <tu tuid="@SPELLS_FIRE_CUSTOM">
              <tuv xml:lang="EN-US"><seg>Fireball</seg></tuv>
              <tuv xml:lang="DE-DE"><seg>Feuerball</seg></tuv>
            </tu>
            <tu tuid="@SPELLS_TOGGLE_B">
              <tuv xml:lang="FR-FR"><seg>Bascule</seg></tuv>
              <tuv xml:lang="EN-US"><seg>Toggle</seg></tuv>
            </tu>
          </body>
        </tmx>
        """;

    [Fact]
    public void Builder_keeps_document_order_across_spell_types()
    {
        var entries = SpellCatalogBuilder.Build(new StringReader(SpellsXml), new StringReader(LocalizationXml));

        Assert.Equal(new[] { "PASSIVE_A", "FIREBALL", "TOGGLE_B", "NO_NAME" }, entries.Select(e => e.Id));
        Assert.Equal(new[] { 0, 1, 2, 3 }, entries.Select(e => e.Index));
        Assert.Equal(new[] { "Passif A", "Fireball", "Bascule", "NO_NAME" }, entries.Select(e => e.Fr));
        Assert.Equal(new[] { "Passive A", "Fireball", "Toggle", "NO_NAME" }, entries.Select(e => e.En));
    }

    // Vu en jeu : un sort canalisé (activespell avec un <channelingspell> direct) occupe deux index.
    private const string ChannelingXml = """
        <spells>
          <activespell uniquename="ICESHARD" />
          <activespell uniquename="FROST_TARGETED_CHANNEL">
            <channelingspell channeltime="3"><dummy /></channelingspell>
          </activespell>
          <activespell uniquename="NOT_CHANNELED"><deeper><channelingspell /></deeper></activespell>
          <activespell uniquename="FROST_TARGETED_CHANNEL_EFFECT" />
        </spells>
        """;

    [Fact]
    public void Channeled_spells_take_two_indexes()
    {
        var spells = SpellCatalogBuilder.ReadSpells(new StringReader(ChannelingXml));
        Assert.Equal(
            new[] { "ICESHARD", "FROST_TARGETED_CHANNEL", "FROST_TARGETED_CHANNEL", "NOT_CHANNELED", "FROST_TARGETED_CHANNEL_EFFECT" },
            spells.Select(s => s.Id));
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, spells.Select(s => s.Index));
    }

    [Fact]
    public void Catalog_names_and_fallbacks()
    {
        var catalog = new SpellCatalog(new[] { new SpellEntry(5, "FIREBALL", "Boule de feu", "Fireball") });
        Assert.Equal("Boule de feu", catalog.Name(5));
        Assert.Equal("Sort #6", catalog.Name(6));
        Assert.Equal("Attaque auto", catalog.Name(DamageMeter.UnknownSpell));
    }

    [Fact]
    public void Untranslated_effects_take_their_base_spell_name()
    {
        // Vu dans spells.json : le jeu recopie l'id quand la traduction manque (index 3434).
        var catalog = new SpellCatalog(new[]
        {
            new SpellEntry(3433, "HOLYORB", "Orbe sacré", "Holy Orb"),
            new SpellEntry(3434, "HOLYORB_EFFECT", "HOLYORB_EFFECT", "HOLYORB_EFFECT"),
            new SpellEntry(3435, "HOLYORB_EFFECT_PULSE", "HOLYORB_EFFECT_PULSE", ""),
            new SpellEntry(9000, "MYSTERY_AURA_EFFECT", "MYSTERY_AURA_EFFECT", "MYSTERY_AURA_EFFECT"),
            new SpellEntry(9001, "MOB_ONLY", "Nom anglais seulement", "Nom anglais seulement"),
        });
        Assert.Equal("Orbe sacré (effet)", catalog.Name(3434));
        Assert.Equal("Orbe sacré (effet)", catalog.Name(3435));
        Assert.Equal("Mystery aura effect", catalog.Name(9000));
        Assert.Equal("Nom anglais seulement", catalog.Name(9001));
    }

    [Fact]
    public void Catalog_json_round_trip()
    {
        var json = SpellCatalog.ToJson(new[] { new SpellEntry(1, "X", "Éclair", "Bolt") });
        Assert.Contains("Éclair", json);
        var catalog = SpellCatalog.FromJson(json);
        Assert.Equal(1, catalog.Count);
        Assert.Equal("Éclair", catalog.Name(1));
    }

    [Fact]
    public void Missing_or_broken_file_gives_empty_catalog()
    {
        Assert.Equal(0, SpellCatalog.Load(Path.Combine(Path.GetTempPath(), $"absent-{Guid.NewGuid():N}.json")).Count);

        var path = Path.Combine(Path.GetTempPath(), $"spells-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "{ pas du json");
            Assert.Equal(0, SpellCatalog.Load(path).Count);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Hand_edited_file_with_duplicates_or_nulls_still_loads()
    {
        // Un spells.json copié par l'utilisateur ne doit jamais empêcher l'appli de démarrer.
        var catalog = SpellCatalog.FromJson(
            """[{"index":1,"id":"A","fr":"Ancien","en":"Old"},null,{"index":1,"id":"A","fr":"","en":"Fireball"}]""");
        Assert.Equal(1, catalog.Count);
        Assert.Equal("Fireball", catalog.Name(1)); // français vide : anglais
    }
}
