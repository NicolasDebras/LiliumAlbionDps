using AlbionDpsMeter.Core.Albion;

namespace AlbionDpsMeter.Core.Tests;

public class IconUrlsTests
{
    [Fact]
    public void SpellUrl_UsesTheOfficialRenderService()
    {
        Assert.Equal("https://render.albiononline.com/v1/spell/SPRINT_CD_REDUCTION.png?size=64", IconUrls.SpellUrl("SPRINT_CD_REDUCTION"));
        Assert.Equal("https://render.albiononline.com/v1/spell/FIREBALL.png?size=128", IconUrls.SpellUrl("FIREBALL", 128));
    }

    [Fact]
    public void SpellUrl_EscapesTheId()
    {
        Assert.Equal("https://render.albiononline.com/v1/spell/A%2FB%20C%3F.png?size=64", IconUrls.SpellUrl("A/B C?"));
    }

    [Theory]
    [InlineData("FIREBALL", "spell_FIREBALL.png")]
    [InlineData("T4_MAIN@1", "spell_T4_MAIN@1.png")]
    [InlineData("../x/y:z*?", "spell____x_y_z__.png")]
    [InlineData("a\\b|c\"<d>", "spell_a_b_c__d_.png")]
    public void CacheFileName_IsSafe(string id, string expected)
    {
        Assert.Equal(expected, IconUrls.CacheFileName("spell", id));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void EmptyId_IsRejected(string id)
    {
        Assert.Throws<ArgumentException>(() => IconUrls.SpellUrl(id));
        Assert.Throws<ArgumentException>(() => IconUrls.CacheFileName("spell", id));
    }
}
