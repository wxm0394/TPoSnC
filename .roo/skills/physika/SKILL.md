---
name: physika
description: Run physika 0.3.0 physics simulation and baking with the project .venv/bin/python, and verify/export glb/usdc/vat assets via Blender MCP.
---

# Physika + Blender MCP Asset Simulation & Export Guide

## 1. Fixed Python Environment & CLI Paths
- Always invoke `.venv/bin/python` and `.venv/bin/physika` for any `physika` script or CLI command—never call system `python`/`python3`/`pip` or `uvx physika`.
- Verified environment: `physika==0.3.0`, `numpy==2.5.5`, `usd-core==26.11`.
- `physika` does not expose `pk.__version__`; check version via `importlib.metadata.version("physika")`. Confirm unfamiliar parameters with `.venv/bin/python -c "import physika as pk; pk.help('bake'); pk.help('export')"`.

## 2. Units, Coordinate System & Output Paths
- Standard units: meters (m), kilograms (kg), seconds (s), Z-up (defaults: `fps=24`, `gravity=(0, 0, -9.81)`, `substeps=10`, `iterations=10`).
- `--gltf` / `--vat` exports map automatically to Y-up `(X, Z, -Y)`; `.usdc` / `.abc` exports preserve Z-up for Blender.
- Always use a fresh path per bake/export; place intermediate caches in `build/physika/<shot>_<run_id>/` (gitignored).

## 3. Baking & Export Selection
- Run a short `12–24` frame smoke bake first and validate with `take.inspect()` (check `gas_skipped` for gas sims) before full-length bakes.
- **Rigid bodies / small-to-medium fracture**: `.venv/bin/physika export shot.vsim --gltf shot.glb --json` (rigid bodies only, track name `Physika`, verify exit code `0` and `"ok": true`).
- **Large-scale destruction / cloth**: `.venv/bin/physika export shot.vsim --vat shot.vat --json` (keep `mesh.glb`, EXR textures, and `vat.json` together).
- **Fluids / Blender refinement**: `take.export("shot.usdc")` or `take.export("shot.abc")`.
- **Smoke / fire**: `take.export_vdb("volumes")` or `--flipbook` (skip empty frame 0).

## 4. Blender MCP Visual Verification
- Call `get_addon_status` first to confirm Blender MCP connectivity.
- After importing `.usdc`/`.abc`/`.glb` via `execute_blender_code`, always verify scale, orientation, and interpenetration with `get_scene_info` (`placement,details,topology`) and `look` before refining materials and exporting the final `.glb`.
- For short single-file cloth `.glb` (`<= 12` frames), sample `evaluated_get(depsgraph)` vertices on a temporary Blender copy into Shape Keys and export as glTF Morph Targets.
