using SilverCopper.CoreSim.Currency;
using SilverCopper.CoreSim.Logistics;
using Xunit;

namespace SilverCopper.CoreSim.Tests.Logistics;

public class StorageRegistryTests
{
    private static readonly CurrencyId QingWenyin = new("qing_wenyin");

    private static CurrencyLot MakeLot(long id)
    {
        return new CurrencyLot(
            id,
            QingWenyin,
            new MassMg(37300),
            new PurityBps(9350),
            new PurityBps(650),
            new NominalAmount(QingWenyin, 1));
    }

    [Fact]
    public void RegisterLot_StoresLocation()
    {
        var reg = new StorageRegistry();
        var lot = MakeLot(1);
        var loc = new StorageLocation(StorageKind.Warehouse, "wh1");
        reg.RegisterLot(lot, loc);
        Assert.Equal(loc, reg.GetLotLocation(1));
    }

    [Fact]
    public void RegisterLot_Duplicate_Throws()
    {
        var reg = new StorageRegistry();
        var lot = MakeLot(1);
        reg.RegisterLot(lot, new StorageLocation(StorageKind.Warehouse, "wh1"));
        Assert.Throws<InvalidOperationException>(() =>
            reg.RegisterLot(lot, new StorageLocation(StorageKind.Warehouse, "wh2")));
    }

    [Fact]
    public void TransferLot_MovesLocation()
    {
        var reg = new StorageRegistry();
        var lot = MakeLot(1);
        var from = new StorageLocation(StorageKind.Warehouse, "wh1");
        var to = new StorageLocation(StorageKind.ShipHold, "ship1");
        reg.RegisterLot(lot, from);
        reg.TransferLot(1, to);
        Assert.Equal(to, reg.GetLotLocation(1));
        Assert.Empty(reg.GetLotsAt(from));
        Assert.Contains(1, reg.GetLotsAt(to));
    }

    [Fact]
    public void TransferLot_Unregistered_Throws()
    {
        var reg = new StorageRegistry();
        Assert.Throws<KeyNotFoundException>(() =>
            reg.TransferLot(999, new StorageLocation(StorageKind.Warehouse, "wh1")));
    }

    [Fact]
    public void GetLotsAt_ReturnsEmptyForUnknownLocation()
    {
        var reg = new StorageRegistry();
        Assert.Empty(reg.GetLotsAt(new StorageLocation(StorageKind.Warehouse, "none")));
    }
}
