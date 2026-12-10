# Touhou Cirno Snowball Fight · 项目协作约定

> 本文件供后续会话（人或 AI）快速了解项目规范。规范来源：`策划案/制作要求.docx`。
> 修改场景、脚本、资产前请先读本文件。

## 1. 必须遵守的制作要求

1. **场景必须用 MCP 操作 Godot 编辑器搭建**
   - 一律通过 Godot-MCP（本会话中的 `mcp__godot__*` 工具）在**运行中的编辑器**里创建、编辑 3D 场景；
   - **禁止**在游戏运行时用代码动态生成场景；
   - 场景文件统一放在 `res://scenes/` 下。
2. **角色 / 功能性游戏物体必须是场景预制体**
   - 角色、可复用的功能性物体都要保存为 `.tscn` 预制体，同样放在 `res://scenes/`，方便后续实例化与扩展。
3. **命名风格：驼峰法**
   - 游戏资产名称、文件夹、`.tscn` / `.cs` / `.gd` 文件名使用小驼峰（如 `gameAsset`、`snowballLauncher.tscn`、`playerController.cs`）；
   - C# 类型名按语言惯例用 PascalCase，字段 / 方法 / 局部变量用 camelCase。
4. **编程以 C# 为主**
   - 核心逻辑用 C# 实现；非核心或工具类功能可以用 GDScript 辅助 C#。
5. **目录结构**见第 2 节，不要随意新增顶层目录。
6. **`策划案/` 打包时必须排除**
   - 创建导出预设（`export_presets.cfg`）时，`exclude_filter` 要包含 `策划案/*`。

## 2. 目录结构

| 路径 | 用途 |
| --- | --- |
| `addons/` | 外部插件，目前只放 `godot_mcp/`（Godot-MCP 编辑器插件，勿手改） |
| `data/` | JSON 类数据 / 配置与本地化映射文件，按类别细分（现为 `config/`、`localization/`） |
| `gameAsset/` | 原始游戏资产，按类型细分：`audios/`、`textures/`、`models/`、`shaders/` |
| `scenes/` | 游戏场景 + 角色 / 功能性物体场景预制体，可按种类细分 |
| `scripts/` | 功能代码，以 C# 为主、GDScript 为辅 |
| `策划案/` | 策划文档（`制作要求.docx`、`策划案文档.docx` 等），不参与编译、不打包 |

补充：`TouhouCirnoSnowballFight.csproj` 是 C# 工程文件，`策划案/**` 已从编译项中排除。

## 3. MCP 场景搭建工作流

### 3.1 前置条件

- Godot 编辑器**必须打开本项目**，且 Godot-MCP 插件已连接（插件面板显示 connected）。
- 本地 MCP 服务：`http://127.0.0.1:24275/mcp`（streamable-http，`auth=none`）。
- DSH 侧通过 `@deepseek-ai/dsh-mcp-client` 接入，工具前缀 `mcp__godot__`。

### 3.2 工具一览（14 个）

| 工具 | 用途 |
| --- | --- |
| `rql-query` | 只读查询：场景树、资源、文件、工程设置、日志、编辑器状态 |
| `rql-mutate` | 唯一写入口：`set` / `call` 修改编辑器里的场景与资源（全部可撤销） |
| `rql-schema` | 查 RQL 语法、类型成员、Godot 属性名（`props["snake_case"]`） |
| `screenshot-viewport` / `screenshot-camera` / `screenshot-isolated` | 编辑器视口 / 指定相机 / 孤立物体截图，用于自检 |
| `script-create/read/update/delete/attach-to-node/build/validate/execute` | 脚本文件与 C# 编译、GDScript 校验 |

### 3.3 典型操作

```text
# 新建并保存一个空 3D 场景（根节点 Node3D）
editor | call NewScene("res://scenes/level/testLevel.tscn", "Node3D", "TestLevel")

# 加一个容器节点
root | call AddChild("Node3D", "Props")

# 批量创建物体（一次调用、一次撤销）
range(0, 10) | call editor.CreateNode("MeshInstance3D", {name: "Crate" + $, parent: "Props", position: [$, 0, 0], mesh: {class: "BoxMesh"}})

# 实例化角色预制体
nodes | where name == "Props" | call InstantiateScene("res://scenes/characters/cirno.tscn", {name: "CirnoOne"})

# 查询与自检
nodes | where $ is Node3D | select $ref name class path
editor | select editedScene isPlaying

# 保存当前场景到 .tscn（不调用则改动只在内存里）
editor | call SaveScene()
```

要点：

- 场景改动**必须** `editor | call SaveScene()` 才会写进 `.tscn`。
- 删除 / 覆盖大量匹配对象属于破坏性操作，先 `rql-query` 列出来给用户确认，再执行。
- 改属性优先用 C# 成员名（`Position`、`Visible`）；Godot 原生属性走 `props["snake_case"]`。

### 3.4 端口与配置文件

| 位置 | 内容 |
| --- | --- |
| `%APPDATA%\Godot\app_userdata\Touhou Cirno Snowball Fight\godot-mcp-config.json` | Godot 插件连接配置：`host=http://127.0.0.1:24275`、`connectionMode=Custom`、`authOption=none`、`KeepConnected=true` |
| `%USERPROFILE%\.dsh\profiles\desktop\cordis.patch.yml` | DSH 侧 `mcp-godot` 条目（`serverName: godot`、`url: http://127.0.0.1:24275/mcp`） |
| `.godot\mcp-server\win-x64\` | 缓存的服务端 `gamedev-mcp-server.exe`（9.4.3，随 `.godot/` 被 git 忽略；缺失时插件会从 GitHub Release 重新下载） |

**改端口时两处都要改**，并重启编辑器与服务端。

### 3.5 启动服务端

编辑器里「AI Game Developer」面板点 **Start Server**；或用 PowerShell：

```powershell
$dir = "D:\PROJECT\Godot\touhou-cirno-snowball-fight\.godot\mcp-server\win-x64"
$env:MCP_PLUGIN_PORT = "24275"
$env:MCP_PLUGIN_CLIENT_TRANSPORT = "streamableHttp"
$env:MCP_AUTH = "none"
Start-Process -FilePath "$dir\gamedev-mcp-server.exe" -WorkingDirectory $dir -WindowStyle Hidden
```

`KeepConnected=true` 时插件会自动连上已启动的服务端，无需再点连接。

## 4. 武器（半阴阳玉）音效扩展约定

> 所有与武器（半阴阳玉）相关的音效必须放在 `gameAsset/audios/sfx/weapon/` 下，按武器分子文件夹。

### 4.1 目录结构

```text
gameAsset/audios/sfx/weapon/
├── snowball/                     # 基础远程：雪球
│   ├── snowball_throw.ogg
│   ├── snowball_hit.ogg
│   ├── snowball_special_missileThrow.ogg
│   ├── snowball_special_missileBlast.ogg
│   └── snowball_special_missileBoom.ogg
├── snowMissile/                  # 基础远程：冰锥弹（示例，待补）
├── snowOfuda/                    # 基础远程：雪符（示例，待补）
├── snowSword/                    # 基础近战：雪剑（示例，待补）
└── snowKnife/                    # 基础近战：冰刃（示例，待补）
```

**子文件夹名 = `GameState.RangedWeapon` / `GameState.MeleeWeapon` 的武器 id**（与 `gameAsset/textures/ui/hud/yinyang/{类别}_{名称}.png` 保持一致）。

### 4.2 命名规范

```text
{武器id}_{动作}.ogg            # 普通动作
{武器id}_special_{动作}.ogg    # 蓄力 / 必杀相关动作
```

| 动作名 | 含义 |
| --- | --- |
| `throw` | 非蓄力发射（普攻投射） |
| `hit` | 弹体命中目标 |
| `special_missileThrow` | 蓄力发射导弹 |
| `special_missileBlast` | 导弹尾焰（只播一次，不循环） |
| `special_missileBoom` | 导弹爆炸 |

新增动作时沿用同样方式追加，**不要**把武器音效放到 `sfx/` 根目录或 `ui/` 里。

### 4.3 播放约定

- **常驻动作音**（投掷、发射）：在角色节点下建常驻 `AudioStreamPlayer3D` 复用；
- **一次性世界音**（命中、爆炸）：在命中点临时建 `AudioStreamPlayer3D`，`Finished` 后 `QueueFree`，可在同一帧叠加多个；
- 音量参考：命中 / 爆炸 `+4 dB`，投掷类 `+2 dB`，`UnitSize 6~10`、`MaxDistance 30~60`；
- 所有武器音效均为**单次播放**，不要设置 `AudioStreamWav.LoopMode`。

### 4.4 已接入清单

| 武器 | 音效 | 接入位置 |
| --- | --- | --- |
| `snowball` | throw / hit / special_missileThrow / special_missileBlast / special_missileBoom | `PlayerController` / `Snowball` / `SnowMissile` |

## 5. 近战刀光实现约定（雪剑 / 新月弧光）

> 参考 `策划案/UI动效参考视频/近战光效参考.mp4`（Night Elf Scythe 式扫击），
> 近战刀光采用"程序化月牙网格 + 贴图 shader + 整体扫过淡出"的方案。

### 5.1 原理解析（参考视频）

1. **月牙主体**：不是细拖尾，而是一条**两端收尖、中间最厚的月牙光带**；
2. **整体运动**：月牙作为整体绕角色扫过一小段角度（约 ±14°），并轻微放大；
3. **亮度分布**：刃口（外缘）接近纯白高光，内侧为冰蓝发光，且中心透明；
4. **时间曲线**：出现极快（1~2 帧），保持约 0.15s，再快速淡出，总计约 0.3~0.5s；
5. **叠加方式**：加色混合（`blend_add`），叠在场景上形成强发光；
6. **细节层**：贴图提供纵向剑痕与噪点，避免纯色塑料感；
7. **腐蚀消散**：从尾端沿扫过方向逐渐"烧蚀"消失，边缘带余烬高光（`erode` 参数）；
8. **折射扭曲**：内缘以 `hint_screen_texture` 采样并偏移屏幕 UV，透过刀光能看到背景轻微扭曲；
9. **伴随粒子**：刀光上同时爆散冰晶粒子（雪花贴图、一次性、向外飞散）。

### 5.2 实现结构

| 路径 | 作用 |
| --- | --- |
| `scripts/gameplay/SwordSlashArc.cs` | 程序化生成月牙网格（内外半径、开角、两端收尖），播放扫过/淡出动画 |
| `gameAsset/shaders/swordSlashArc.gdshader` | 贴图采样 + 内蓝外白渐变 + 刃口高光 + 加色混合 |
| `gameAsset/textures/vfx/swordSlash/slashBlade.png` | 剑痕贴图（竖向渐变 + 条纹噪声） |
| `scenes/vfx/weapon/snowSwordSlash.tscn` | 预制件，实例化即自动播放一次 |

### 5.3 关键参数

| 参数 | 默认 | 说明 |
| --- | --- | --- |
| `InnerRadius` | 0.75 | 月牙内缘半径 |
| `OuterRadius` | 2.25 | 刃口半径（略大于剑尖半径 2.13） |
| `ArcDegrees` | 150 | 月牙开角，需略大于判定用的 145° |
| `Thickness` | 0.55 | 月牙厚度占比，越大越"厚重" |

### 5.4 接入方式

```csharp
var slash = GD.Load<PackedScene>("res://scenes/vfx/weapon/snowSwordSlash.tscn")
	.Instantiate<Node3D>();
AddChild(slash);          // 挂到角色下，位置/朝向跟随角色
// 预制件内部 _Ready 会自动 Build + AnimateSweep，0.55s 后自毁
```

新增近战武器（如 `snowKnife`）时，复制该预制件并调整上面的半径/开角/厚度即可；
若要更快更细的刀光，把 `ArcDegrees` 调小、`Thickness` 调低。

## 6. 开发环境

- Godot：`D:\Godot\4.7.2\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe`（.NET / mono 版）
- 打开项目：

  ```powershell
  & "D:\Godot\4.7.2\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe" --path "D:\PROJECT\Godot\touhou-cirno-snowball-fight" -e
  ```

- 构建 C#：`dotnet build TouhouCirnoSnowballFight.csproj`
- 渲染后端：`mobile` + D3D12；物理：Jolt Physics；工程特性：`4.7 / C# / Mobile`。

## 7. 当前进度

- [x] 目录骨架、C# 工程、Godot-MCP 接入（编辑器 ↔ DSH 已打通）
- [ ] 策划案（`策划案/策划案文档.docx` 目前只有标题）
- [ ] 导出预设（`export_presets.cfg`，需排除 `策划案/`）
- [ ] 基础场景 / 角色预制体
