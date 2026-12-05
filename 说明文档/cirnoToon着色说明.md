# 琪露诺卡通着色（cirnoToon）说明

用 Godot 4.7 的 `Shader` 复刻 Blender 里 VRM MToon 的平涂卡通观感，替代 glTF 导入后默认的 PBR 材质
（原 GLB 的材质是 metallic=1 / roughness=1 的近似结果，直接用会偏灰偏暗）。

## 文件

| 路径 | 说明 |
| --- | --- |
| `gameAsset/shaders/cirnoToon.gdshader` | 主着色器：两段式明暗 + 可选边缘光 + 可选内缘描边 |
| `gameAsset/shaders/cirnoToonTransparent.gdshader` | 半透明版本，给冰翼这类 Alpha 混合表面用 |
| `gameAsset/shaders/cirnoToonOutline.gdshader` | 外壳描边：反转外壳（法线外扩 + 只渲染背面），宽度按屏幕像素，带 alpha 剔除 |
| `gameAsset/models/character/cirno/cirno.glb` | 角色模型（7 网格 + 204 骨骼 + 7 个动画） |
| `gameAsset/materials/cirno/*.tres` | 琪露诺专属材质：17 个表面材质 + 17 个描边材质 |
| `scenes/characters/cirno.tscn` | 角色预制体：cirno.glb 实例 + 逐面材质覆盖（`[editable path="Model"]`），`autoplay = Idle` |
| `scenes/preview/cirnoToonPreview.tscn` | 预览场景：相机 / 主光 / 补光 / 环境 / 地面 + 角色实例 |

## 动画

`Model/AnimationPlayer` 里有 7 段，全部 30 fps、原地播放（位移交给游戏逻辑）：

| 动画 | 时长 | 类型 |
| --- | ---: | --- |
| `Idle` | 4.0 s | 循环（预制体默认播放） |
| `Sneak` | 1.6 s | 循环 |
| `Walk` | 1.0 s | 循环 |
| `Run` | 0.8 s | 循环 |
| `Roll` | 1.2 s | 单次（原地侧滚） |
| `RangedAttack` | 1.6 s | 单次 |
| `MeleeAttack` | 1.2 s | 单次 |

换默认动作：改 `scenes/characters/cirno.tscn` 里 `Model/AnimationPlayer` 的 `autoplay`。
在编辑器里单独看某一段：选中该 `AnimationPlayer`，在底部 Animation 面板切 clip 后点播放。

## 颜色从哪来

GLB 里贴图是白底、`baseColorFactor` 在导出时丢了，所以纯看 GLB 会得到"白裙子"。
实际颜色取自 `Cirno模型/Cirno_VRM.vrm` 的 `VRMC_materials_mtoon`：

- `baseColorFactor` → 材质的 `base_color`（亮部颜色）
- `shadeColorFactor` → 材质的 `shade_color`（暗部颜色）

两者在 VRM 里是**线性空间**，而 Godot 的 `source_color` uniform 会按 sRGB 再转一次，
所以写入前先做 `linear → sRGB` 编码，最终在着色器里正好还原成 VRM 的线性值。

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

所有表面（身体 / 手套 / 裙子 / 头发 / 蝴蝶结 / 脸 / 领结 / 冰翼）统一用**外壳描边**：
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

1. 打开 `scenes/preview/cirnoToonPreview.tscn`，编辑器视口即所见（角色为绑定姿势）。
2. 按 F6 运行该场景：`AnimationPlayer` 的 `autoplay = Idle`，会播放待机动画。
3. 想换视角改 `MainCamera` 的 `position` / `rotation_degrees`；光方向在材质里的 `light_direction`
   （17 个材质要一起改，用编辑器脚本批量设更快）。

## 已知差异 / 后续可做

- 手套指尖 / 胸前带子那几片是**贴图里 alpha 基本为 0 的透明面**：主材质被 alpha 剪切掉，描边通道现在也跟着
  按 alpha 丢弃，所以不会再出现灰块或碎线。放大到极限时仍可能看到 1~2 像素的锯齿，属于低分辨率下的正常现象。
- 头发 / 睫毛这类带 alpha 边缘的贴图，描边会沿 alpha 边界略微呈点状（alpha_cutoff 越小越实，0.1 是折中值）。
- 没有接收阴影，也没有 MatCap / 高光；MToon 的 `_ShadeTexture`、`_MatCap` 等贴图未导出到 GLB，无法还原。
- 材质按网格表面逐个覆盖，以后若替换 `gameAsset/models/character/cirno/cirno.glb`，需要重新生成一遍
  `gameAsset/materials/cirno/`（17 个表面材质 + 17 个描边材质），并重新挂到 `scenes/characters/cirno.tscn` 上。
