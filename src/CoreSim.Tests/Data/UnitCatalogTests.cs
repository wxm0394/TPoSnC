using SilverCopper.CoreSim.Metrology;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Data;

public class UnitCatalogTests
{
    [Fact]
    public void Load_AllUnitsPresent()
    {
        var cat = UnitCatalog.Load();
        Assert.True(cat.TryGet("mg", out _));
        Assert.True(cat.TryGet("qing_fen", out _));
        Assert.True(cat.TryGet("qing_qian", out _));
        Assert.True(cat.TryGet("qing_liang", out _));
        Assert.True(cat.TryGet("japanese_momme", out _));
        Assert.True(cat.TryGet("japanese_kan", out _));
        Assert.True(cat.TryGet("spanish_dollar", out _));
    }

    [Fact]
    public void QingLiang_Is37300Mg()
    {
        var cat = UnitCatalog.Load();
        Assert.Equal(37300, cat.Get("qing_liang").Milligrams);
    }

    [Fact]
    public void QingQian_Is3730Mg()
    {
        var cat = UnitCatalog.Load();
        Assert.Equal(3730, cat.Get("qing_qian").Milligrams);
    }

    [Fact]
    public void QingFen_Is373Mg()
    {
        var cat = UnitCatalog.Load();
        Assert.Equal(373, cat.Get("qing_fen").Milligrams);
    }

    [Fact]
    public void JapaneseMomme_Is3750Mg()
    {
        var cat = UnitCatalog.Load();
        Assert.Equal(3750, cat.Get("japanese_momme").Milligrams);
    }

    [Fact]
    public void JapaneseKan_Is3750000Mg()
    {
        var cat = UnitCatalog.Load();
        Assert.Equal(3750000, cat.Get("japanese_kan").Milligrams);
    }

    [Fact]
    public void SpanishDollar_Is27468Mg()
    {
        var cat = UnitCatalog.Load();
        Assert.Equal(27468, cat.Get("spanish_dollar").Milligrams);
    }
}
