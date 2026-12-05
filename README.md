# Touhou Cirno Snowball Fight

东方 Project 同人 3D 雪仗游戏（Godot 4.7.2 / .NET / Mobile 渲染）。

## 状态

策划案尚未编写（`策划案/策划案文档.docx` 仅有标题），当前处于工程骨架 + 工具链搭建阶段。

## 环境

- Godot 4.7.2 (.NET/mono)：`D:\Godot\4.7.2\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe`
- .NET SDK 10.0.402（工程目标框架 `net8.0`）
- 渲染 `mobile` + D3D12，物理 Jolt Physics

## 打开与构建

```powershell
# 打开编辑器
& "D:\Godot\4.7.2\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path "D:\PROJECT\Godot\touhou-cirno-snowball-fight" -e

# 只构建 C#
dotnet build TouhouCirnoSnowballFight.csproj
```

## 场景搭建方式（重要）

按 `策划案/制作要求.docx`，**所有场景与预制体都必须通过 Godot-MCP 在编辑器里搭建，禁止运行时用代码生成场景**。
场景/预制体放在 `res://scenes/`，命名用驼峰法。

- MCP 服务：`http://127.0.0.1:24275/mcp`（auth=none）
- DSH 侧工具前缀：`mcp__godot__*`（`rql-query` / `rql-mutate` / `rql-schema` / 截图 / 脚本工具）
- 详细工作流、端口配置、启动命令见 [AGENTS.md](AGENTS.md)

## 目录

```
addons/       编辑器插件（godot_mcp）
data/         JSON 数据与本地化配置
gameAsset/    原始素材（audios / textures / models / shaders）
scenes/       场景与角色、功能性物体预制体
scripts/      C# 为主、GDScript 辅助
策划案/       策划文档（不参与编译、不打包）
```
