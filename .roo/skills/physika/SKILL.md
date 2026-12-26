---
name: physika
description: 使用项目 .venv/bin/python 运行 physika 0.3.0 物理仿真与烘焙，并配合 Blender MCP 验收导出 glb/usdc/vat 资产。
---

# Physika + Blender MCP 资产仿真与导出规范

## 1. 固定 Python 环境与 CLI 路径
- 运行任何 `physika` 脚本或 CLI 时，强制使用 `.venv/bin/python` 和 `.venv/bin/physika`，禁止直接调用系统 `python`/`python3`/`pip` 或 `uvx physika`。
- 已验证环境：`physika==0.3.0`、`numpy==2.5.5`、`usd-core==26.11`。
- `physika` 不暴露 `pk.__version__`，查版本用 `importlib.metadata.version("physika")`；不确定的参数先用 `.venv/bin/python -c "import physika as pk; pk.help('bake'); pk.help('export')"` 确认。

## 2. 单位、坐标系与输出路径
- 统一使用米（m）、千克（kg）、秒（s）、Z 轴朝上（默认 `fps=24`、`gravity=(0, 0, -9.81)`、`substeps=10`、`iterations=10`）。
- 导出 `--gltf` / `--vat` 自动映射为 Y-up `(X, Z, -Y)`；导出 `.usdc` / `.abc` 进 Blender 保持 Z-up。
- 每次烘焙与导出必须使用全新路径，中间缓存放 `build/physika/<shot>_<run_id>/`（不提交 Git）。

## 3. 烘焙与导出选型
- 先跑 `12-24` 帧短烘焙并用 `take.inspect()` 校验（气体仿真检查 `gas_skipped`），无误再跑全帧。
- **刚体 / 中小碎裂**：`.venv/bin/physika export shot.vsim --gltf shot.glb --json`（仅支持刚体，动画轨名 `Physika`，检查退出码 0 且 `"ok": true`）。
- **大规模破坏 / 布料**：`.venv/bin/physika export shot.vsim --vat shot.vat --json`（保留目录内 `mesh.glb`、EXR 和 `vat.json`）。
- **流体 / 进 Blender 精修**：`take.export("shot.usdc")` 或 `take.export("shot.abc")`。
- **烟雾 / 火焰**：`take.export_vdb("volumes")` 或 `--flipbook`（跳过第 0 帧空体素）。

## 4. Blender MCP 协同验收
- 涉及 Blender 时先调 `get_addon_status` 确认连接。
- 用 `execute_blender_code` 导入 `.usdc`/`.abc`/`.glb` 后，必须结合 `get_scene_info`（`placement,details,topology`）和 `look` 核验尺寸、朝向与穿模，再精修材质并导出最终 `.glb`。
- 短布料单文件 `.glb`（`<= 12` 帧）在 Blender 临时副本上采样 `evaluated_get(depsgraph)` 顶点为 Shape Keys 后导出 glTF Morph Targets。
