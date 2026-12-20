# 琪露诺卡通着色（cirnoToon）说明

用 Godot 4.7 的 `Shader` 复刻 Blender 里 VRM MToon 的平涂卡通观感，替代 glTF 导入后默认的 PBR 材质
（直接使用导入材质会偏灰偏暗）。

## 文件

| 路径 | 说明 |
| --- | --- |
| `gameAsset/shaders/cirnoToon.gdshader` | 主着色器：两段式明暗 + 可选边缘光 + 可选内缘描边 |
| `gameAsset/shaders/cirnoToonTransparent.gdshader` | 半透明版本，给冰翼这类 Alpha 混合表面用 |
| `gameAsset/shaders/cirnoToonOutline.gdshader` | 外壳描边：反转外壳（法线外扩 + 只渲染背面），宽度按屏幕像素，带 alpha 剔除 |
| `gameAsset/models/character/cirno/cirno.gltf` | 角色模型（8 网格 + 206 骨骼 + 15 个动画；包含分体 `cirnoPinafore` 与新增的 `CLOTH_03~05` 表面） |
| `gameAsset/materials/cirno/*.tres` | 琪露诺专属材质：20 个表面材质 + 20 个描边材质（`cirnoToonCloth3/4/5` 对应新增的 CLOTH_03~05；`cirnoToonCloth2` 对应分体背带裙） |
| `scenes/characters/cirno.tscn` | 角色预制体：`cirno.gltf` 实例 + 逐面材质覆盖（`[editable path="Model"]`）；模型节点路径为 `Model/cirno/Skeleton3D/...` |
| `gameAsset/models/character/cirno/textures/cirno_pinafore_*.png` | 分体背带裙的 6 套配色贴图；当前材质使用 `cirno_pinafore_original.png` |

## 动画

`Model/AnimationPlayer` 里有 15 段，全部 30 fps、原地播放（位移交给游戏逻辑）：

| 动画 | 时长 | 类型 |
| --- | ---: | --- |
| `Idle` | 4.0 s | 循环 |
| `Walk` | 1.0 s | 循环 |
| `Run` | 0.8 s | 循环 |
| `Sneak` | 1.6 s | 循环 |
| `Float` | 2.4 s | 循环 |
| `Charge` | 1.6 s | 循环 |
| `Dazed` | 4.8 s | 循环 |
| `Jump` | 1.2 s | 单次 |
| `Roll` | 1.2 s | 单次（原地侧滚） |
| `RangedAttack` | 1.6 s | 单次 |
| `MeleeAttack` | 1.2 s | 单次 |
| `Hit` | 0.533 s | 单次 |
| `Knockback` | 1.6 s | 单次 |
| `GetUp` | 0.667 s | 单次 |
| `IceBeam` | 1.4 s | 单次 |

循环标志（Charge、Dazed、Float、Idle、Run、Sneak、Walk）保存在
`gameAsset/models/character/cirno/cirno.gltf.import` 的 `_subresources` 里；以后重新导入模型时如果这个导入配置被重置，
需要在导入面板里把这 7 段重新设为循环。

`cirno.tscn` 里的实例不设 `autoplay`；`PlayerController` 和 `Showroom` 在运行时根据状态主动播放。
在编辑器里单独看某一段：选中 `Model/AnimationPlayer`，在底部 Animation 面板切 clip 后点播放。

## 颜色从哪来

导入的 glTF 材质仍然只是 PBR 近似，所以角色表面继续使用 toon 材质覆盖。
已有部件的颜色沿用原 VRM 的 `VRMC_materials_mtoon`：

- `baseColorFactor` → 材质的 `base_color`（亮部颜色）
- `shadeColorFactor` → 材质的 `shade_color`（暗部颜色）

两者在 VRM 里是**线性空间**，而 Godot 的 `source_color` uniform 会按 sRGB 再转一次，
所以写入前先做 `linear → sRGB` 编码，最终在着色器里正好还原成 VRM 的线性值。

本次新模型新增的部分：

- 分体 `cirnoPinafore` 使用 `textures/cirno_pinafore_original.png`，亮部为白色、暗部取
  `textures/pinafore_palettes.json` 中 `original` 的 `shade_color`。
- `CLOTH_03~05` 使用白色织物贴图，亮部为白色，暗部沿用原连衣裙的蓝色阴影。
- 另外 5 套背带裙配色贴图（crimson / emerald / violet / midnight / sakura）已随模型提供，
  但当前尚未接入游戏内换色入口。

### 透明区域（沿用旧模型）

新 glTF 的 `image_02.png` 和六张背带裙贴图默认都是不透明的；为保持旧模型效果，已补回 alpha：

- `textures/image_02.png`：沿用旧 `cirno__10.png` 的 alpha。新贴图的 UV 布局与旧贴图一致，
  上衣遮挡的上身/肩部本体因此重新变透明。
- `textures/cirno_pinafore_*.png`：按新 `cirnoPinafore` 网格里 5 个蝴蝶结/带子 UV 岛写入透明，
  主裙面不受影响；toon 材质与描边都走同一套 alpha 裁剪，所以透明带子不会再显示或描边。

如果以后重新导出或覆盖这些贴图，需要带上这些 alpha，否则透明部件会重新显示。

## 着色模型

```
亮部 = 贴图 × base_color
暗部 = 贴图 × shade_color
N·L 在 threshold±softness 之间平滑过渡（softness 越小越"硬边"）
```

不参与 Godot 的光照（`unshaded` + 固定 `light_direction`），
好处是颜色不会被场景灯光能量、色调映射带偏，和 Blender 预览一致；
代价是不接收实时阴影（角色仍会向地面投影，那由 DirectionalLight3D 负责）。

## 描边

所有表面（身体 / 手套 / 裙子 / 新增的背带裙与白色布层 / 头发 / 蝴蝶结 / 脸 / 领结 / 冰翼）统一用**外壳描边**：
`cirnoToonOutline.gdshader` 作为材质的 `next_pass`，沿法线外扩后只渲染背面。

- 偏移量按**屏幕像素**计算（`outline_pixels`），不随距离/缩放变粗。
- **描边通道会采样同一张贴图的 alpha**（`alpha_cutoff`，默认 0.1）：透明贴图区域（胸前的带子、手套指尖
  那几片透明面）不会再被描边画成实心灰块——这正是之前"指尖描边碎掉 / 身前出现灰片"的原因，不是几何问题。
- 冰翼是半透明材质（`cirnoToonTransparent`，整体 alpha 0.42），描边单独用偏蓝的颜色
  （`0.46, 0.62, 0.93`，1.2px），边缘像冰晶的冷光，而不是硬黑边。
  半透明表面会让外壳背面透一点过来，所以冰翼看起来会比不加描边时更实、更蓝；想更透就把
  `cirnoToonCirno_IceWings0Outline.tres` 的 `outline_pixels` 调小，或把它的 `next_pass` 置空。

> `cirnoToon.gdshader` 里还留了一个可选的 `edge_darken`（菲涅尔内缘压暗），当前**没有启用**，
> 需要"无几何伪影的软描边"时可以给某个材质单独打开。

## 参数

| uniform | 作用 | 默认 |
| --- | --- | --- |
| `albedo_texture` / `base_color` | 基础贴图与亮部颜色 | 白 |
| `shade_color` | 暗部颜色 | 浅蓝白 |
| `light_direction` | 世界空间主光方向（由表面指向光源） | (0.18, 0.42, 0.89) |
| `shade_threshold` / `shade_softness` | 明暗分界与柔和度 | 0 / 0.05（皮肤 0.18） |
| `shade_strength` | 暗部强度 | 1 |
| `rim_color` / `rim_strength` / `rim_power` | 边缘光（头发、蝴蝶结、冰翼开了 0.12） | 0 |
| `edge_color` / `edge_darken` / `edge_power` | 可选的内缘描边（当前未启用） | 0（关闭） |
| `alpha_scissor` | 主材质的 Alpha 剪切阈值 | 0.5 |
| `albedo_texture` / `alpha_cutoff` | 描边材质用的贴图与 Alpha 阈值（透明处不出描边） | 0.1 |
| `outline_pixels` / `max_pixels` / `outline_color` | 外壳描边的像素宽度、上限与颜色 | 1.5 / 3 / 灰紫（冰翼 1.2 / 2.5 / 冰蓝） |

## 预览

- 训练室 `scenes/rooms/trainingRoom.tscn` 的玩家和训练人偶都实例化 `scenes/characters/cirno.tscn`，可直接观察新模型与材质。
- 大厅的 `Showroom` 会在运行时加载同一个角色预制体，多角色展示时会自动播放 `Idle` / `Run` 等动作。
- 在编辑器中单独查看角色时，打开 `scenes/characters/cirno.tscn`，选中 `Model/AnimationPlayer` 手动播放某一 clip；
  想统一改光照方向可改材质里的 `light_direction`（20 个表面材质要一起改）。

## 已知差异 / 后续可做

- 手套指尖 / 胸前带子那几片是**贴图里 alpha 基本为 0 的透明面**：主材质被 alpha 剪切掉，描边通道现在也跟着
  按 alpha 丢弃，所以不会再出现灰块或碎线。放大到极限时仍可能看到 1~2 像素的锯齿，属于低分辨率下的正常现象。
- 头发 / 睫毛这类带 alpha 边缘的贴图，描边会沿 alpha 边界略微呈点状（alpha_cutoff 越小越实，0.1 是折中值）。
- 没有接收阴影，也没有 MatCap / 高光；MToon 的 `_ShadeTexture`、`_MatCap` 等贴图未导出到 glTF，无法还原。
- 材质按网格表面逐个覆盖，以后若替换 `gameAsset/models/character/cirno/cirno.gltf`，需要重新生成一遍
  `gameAsset/materials/cirno/`（当前 20 个表面材质 + 20 个描边材质），并重新挂到 `scenes/characters/cirno.tscn` 上。
  新模型当前节点层级为 `Model/cirno/Skeleton3D/...`（`cirnoBow` 挂在 `J_Bip_C_Head` 下），动画播放器仍在 `Model/AnimationPlayer`。
