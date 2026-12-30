# GodotClient Reserved Addon Slots

This directory reserves space for the four open-source addons specified in `ARCHITECTURE.md` §9. All directories are currently empty placeholders (`.gitkeep` only) pending integration. **Addons must never become a second ledger**: they do not store how much money the player has—only presentation and input.

| Directory | Purpose | Boundary |
|------|------|------|
| `inventory-system/` | Tokan stowage (2.5D) grid visuals | Dragging emits `TransferLot` / stowage commands only; never mutates lot structures directly |
| `tau-plot/` | Dual Y-axis chart (silver/copper ratio) | Series points come from intel or local snapshot appraisals tagged with `Tick`; remote series may have gaps and lag |
| `godot-statecharts/` | View mirror for authoritative policy state | Mirrors player-visible state only; choices emit commands (petition, permit, violation); core always wins on mismatch |
| `godot_dialogue_manager/` | Statecraft treatises & interpreter dialogue | Sole economic consequence is enqueuing commands; dialogue variables must never hold spendable money |

## Integration Rules

- Addon scripts **must not** `using SilverCopper.CoreSim.*`; consume only DTOs exposed by `Bridge/`.
- Addons must not hold spendable balances; all economic effects enqueue through `SimulationBridge`.
- If view state diverges from core state, core is authoritative and the view self-corrects on the next snapshot.
- Copper-before-silver ratios, settlement delays, and blue-cash wedges live in `data/policy/` and `data/currencies/`, never in statechart variables.
