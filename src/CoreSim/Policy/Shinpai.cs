namespace SilverCopper.CoreSim.Policy;

/// <summary>
/// A Shinpai (信牌) — the permit required to enter Nagasaki.
/// The authoritative state lives in CoreSim/Policy, not in dialogue scripts.
/// </summary>
public sealed class Shinpai
{
    public long Id { get; }

    public string HolderHouseId { get; }

    public int ValidMonths { get; }

    public long IssuedTick { get; }

    public long ExpiresTick { get; }

    public bool IsRevoked { get; private set; }

    public Shinpai(long id, string holderHouseId, int validMonths, long issuedTick)
    {
        Id = id;
        HolderHouseId = holderHouseId;
        ValidMonths = validMonths;
        IssuedTick = issuedTick;
        ExpiresTick = issuedTick + validMonths * 30; // approximate; exact calendar handled by LunarClock
    }

    public void Revoke() => IsRevoked = true;

    public bool IsValidAt(long tick) => !IsRevoked && tick <= ExpiresTick;
}
