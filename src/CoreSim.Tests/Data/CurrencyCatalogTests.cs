using SilverCopper.CoreSim.Currency;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Data;

public class CurrencyCatalogTests
{
    [Fact]
    public void Load_AllCurrenciesPresent()
    {
        var cat = CurrencyCatalog.Load();
        Assert.True(cat.TryGet(new CurrencyId("qing_wenyin"), out _));
        Assert.True(cat.TryGet(new CurrencyId("keicho_chogin"), out _));
        Assert.True(cat.TryGet(new CurrencyId("genroku_chogin"), out _));
        Assert.True(cat.TryGet(new CurrencyId("hoeihou_silver"), out _));
        Assert.True(cat.TryGet(new CurrencyId("spanish_dollar"), out _));
        Assert.True(cat.TryGet(new CurrencyId("qing_zhizhi_huangqian"), out _));
        Assert.True(cat.TryGet(new CurrencyId("qianlong_qingqian"), out _));
        Assert.True(cat.TryGet(new CurrencyId("private_small_cash"), out _));
        Assert.True(cat.TryGet(new CurrencyId("kan_ei_tsuho"), out _));
    }

    [Fact]
    public void QingWenyin_IsSilver()
    {
        var cat = CurrencyCatalog.Load();
        var def = cat.Get(new CurrencyId("qing_wenyin"));
        Assert.True(def.IsSilver);
        Assert.False(def.IsCopper);
    }

    [Fact]
    public void QianlongQingqian_HasHigherWedgeThanHuangqian()
    {
        var cat = CurrencyCatalog.Load();
        var qingqian = cat.Get(new CurrencyId("qianlong_qingqian"));
        var huangqian = cat.Get(new CurrencyId("qing_zhizhi_huangqian"));
        Assert.True(qingqian.PrivateMeltWedgeBps > huangqian.PrivateMeltWedgeBps);
        Assert.Equal(200, qingqian.TinBps);
    }

    [Fact]
    public void KeichoChogin_HasSilver8000()
    {
        var cat = CurrencyCatalog.Load();
        var def = cat.Get(new CurrencyId("keicho_chogin"));
        Assert.Equal(8000, def.DefaultSilverPurity.Bps);
    }

    [Fact]
    public void HoeihouSilver_HasSilver2000Copper8000()
    {
        var cat = CurrencyCatalog.Load();
        var def = cat.Get(new CurrencyId("hoeihou_silver"));
        Assert.Equal(2000, def.DefaultSilverPurity.Bps);
        Assert.Equal(8000, def.DefaultCopperPurity.Bps);
    }

    [Fact]
    public void Get_UnknownCurrency_Throws()
    {
        var cat = CurrencyCatalog.Load();
        Assert.Throws<KeyNotFoundException>(() => cat.Get(new CurrencyId("nonexistent")));
    }
}
