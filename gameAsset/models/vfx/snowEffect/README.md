# 雪特效模型 / Snow VFX Kit

爆炸与命中类特效使用的 **6 个独立 3D 网格**，全部按名称分类导出在本目录下。

```
vfx/
├─ snowExplosion/
│  ├─ snowExplosion.gltf
│  └─ snowExplosion.bin
├─ snowShockwave/
├─ snowImpactStar/
├─ iceShardBurst/
├─ snowPuff/
├─ snowHitSplash/
└─ README.md
```

## 资产索引

| 名称 | 用途 | 尺寸（约） | 面数 / 三角面 |
|---|---|---|---|
| `snowExplosion` | 雪爆核心：中心对称的雪/冰晶爆发 | 0.76 m | 707 / 1,150 |
| `snowShockwave` | 地面冲击波：水平 XY 环 + 外缘冰刺 | 1.21 m | 976 / 1,888 |
| `snowImpactStar` | 命中闪光：8 角星形，面向 -Y | 0.60 m | 378 / 732 |
| `iceShardBurst` | 冰晶碎片：14 根三向冰晶二次迸射 | 0.63 m | 482 / 788 |
| `snowPuff` | 雪雾团：低模雪团，可缩放/淡出 | 0.38 m | 848 / 1,464 |
| `snowHitSplash` | 命中雪溅：地面小皇冠雪溅 + 冰环 | 0.52 m | 618 / 1,144 |

## 通用说明

- 全部为**静态网格**：无骨骼、无贴图、无动画。
- 材质是**发光平色**（白 / 雪白 / 冰蓝 / 深冰蓝），在暗背景下对比明显。
- **没有相机、灯光、地面、背景**；glTF 只包含特效网格本身。
- 原点在特效中心：
  - `snowShockwave` 位于水平 **XY** 平面，贴地放大。
  - `snowImpactStar` 面向 **-Y**，直接放在命中点。
  - `snowHitSplash` 的底面在 Z=0，适合贴地。
- 放大、淡出、旋转、拖尾由引擎控制；需要半透明/叠加时在引擎材质里改。
- 每个资产都是 glTF Separate（`.gltf` + `.bin`），单节点。

## 组合建议

- **雪弹命中**：`snowImpactStar` + `snowHitSplash` + `iceShardBurst`
- **雪球爆炸**：`snowExplosion` + `snowShockwave` + `snowPuff` + `iceShardBurst`
- **破冰/击碎**：`iceShardBurst` + `snowPuff`
