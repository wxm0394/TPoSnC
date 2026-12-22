using System.Collections.Generic;
using SilverCopper.GodotClient.Bridge;

namespace SilverCopper.GodotClient.View;

/// <summary>
/// Abstraction for the dual-Y-axis price chart renderer. The concrete
/// implementation draws via Godot's _Draw; a future tau-plot addon can
/// implement this interface without touching CoreSim types.
/// </summary>
public interface IPriceChartRenderer
{
    /// <summary>Feeds a new price observation into the chart series.</summary>
    void Push(PricePointDto point);

    /// <summary>Clears all series (e.g. after loading a save).</summary>
    void Reset();

    /// <summary>Returns the current series for inspection/testing.</summary>
    IReadOnlyList<PricePointDto> Series { get; }
}
