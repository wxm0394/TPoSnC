using SilverCopper.CoreSim.Markets;

namespace SilverCopper.CoreSim.Simulation;

/// <summary>
/// A command is an intent from a player or AI. Commands are enqueued and applied
/// in the command phase of the day tick. The order book is never mutated mid-clearing.
/// </summary>
public abstract record Command
{
    public long EnqueuedTick { get; init; }
}

/// <summary>Command to sail a ship along a route.</summary>
public sealed record SailCommand(long ShipId, string RouteId) : Command;

/// <summary>Command to transfer a currency lot between storage locations.</summary>
public sealed record TransferLotCommand(long LotId, string TargetLocationId) : Command;

/// <summary>Command to transfer a good stack between storage locations.</summary>
public sealed record TransferStackCommand(long StackId, string TargetLocationId) : Command;

/// <summary>Command to request a Shinpai for a trading house.</summary>
public sealed record RequestShinpaiCommand(long HouseId) : Command;

/// <summary>
/// Command to place an order on a market node's order book. The order must already
/// be constructed with its escrowed item registered at the escrow location.
/// </summary>
public sealed record PlaceOrderCommand(string PortId, Markets.Order Order) : Command;

/// <summary>Command to cancel a resting order on a market node's order book.</summary>
public sealed record CancelOrderCommand(string PortId, long OrderId) : Command;

/// <summary>
/// Command to submit a memorial (经世策论) to influence the Wealth Ideology Scale
/// and gain reputation.
/// </summary>
public sealed record SubmitMemorialCommand(string MemorialId) : Command;
