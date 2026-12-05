# 雪境 UI 资产 / Snowy UI Kit

给 Godot 4 用的 2D UI 素材包，风格对齐雪屋、琪露诺和雪境 3D 资产：**冷色雪/冰 + 深蓝描边 + 圆润 Q 版块面 + 少量雪花装饰**。

![UI 资产总览](ui_assets_overview.png)

![UI 风格演示](previews/ui_style_demo.png)

## 命名与目录

所有**文件夹、控件分类、预览图**已改为英文命名；资源 PNG 原本就是英文语义名，保持不变。

```
uiAssets/
├─ 01_buttons/              24 个
├─ 02_panels/               6 个
├─ 03_text_inputs/          8 个
├─ 04_selection_controls/  19 个
├─ 05_sliders_progress/    14 个
├─ 06_tabs/                 5 个
├─ 07_lists_trees/          9 个
├─ 08_menus_tooltips/       7 个
├─ 09_icons/               25 个
├─ 10_decorations/          6 个
├─ previews/                分类预览 + UI 风格演示
├─ ui_manifest.json         尺寸 / 9-slice / Godot 用途
├─ ui_assets_overview.png   总览图
└─ README.md
```

共 **123 个控件透明 PNG**（另有 11 张分类预览与 1 张总览图），全部为 **RGBA 透明背景**。文字没有烘焙进图片，交给 Godot 的 Theme/Font 渲染。

### 旧路径 → 新路径

| 旧目录 | 新目录 |
|---|---|
| `UI资产/` | `uiAssets/` |
| `01_按钮/` | `01_buttons/` |
| `02_面板/` | `02_panels/` |
| `03_输入框/` | `03_text_inputs/` |
| `04_选择控件/` | `04_selection_controls/` |
| `05_滑块与进度/` | `05_sliders_progress/` |
| `06_标签页/` | `06_tabs/` |
| `07_列表与树/` | `07_lists_trees/` |
| `08_菜单与提示/` | `08_menus_tooltips/` |
| `09_图标/` | `09_icons/` |
| `10_装饰/` | `10_decorations/` |
| `预览/` | `previews/` |
| `UI资产_总览.png` | `ui_assets_overview.png` |
| `预览/UI_风格演示.png` | `previews/ui_style_demo.png` |

## 覆盖的控件

| 分类目录 | 内容 |
|---|---|
| `01_buttons` | 主按钮、次按钮、幽灵按钮、危险按钮，各 normal / hover / pressed / disabled；小按钮、图标按钮 |
| `02_panels` | 主面板、卡片、对话框、PopupPanel、Window 主体、标题栏、Tooltip 深色面板 |
| `03_text_inputs` | LineEdit / TextEdit 的 normal / focus / disabled；SpinBox 上下按钮 |
| `04_selection_controls` | CheckBox、CheckButton、RadioButton 的开关 / hover / disabled；OptionButton 四态 |
| `05_sliders_progress` | H/V Slider 轨道与抓取球、ProgressBar 背景/填充、H/V ScrollBar、HSplit/VSplit 抓取条 |
| `06_tabs` | Tab normal / hover / selected / disabled + TabContainer 面板 |
| `07_lists_trees` | ItemList / Tree 的 normal / hover / selected，Tree 展开/收起图标 |
| `08_menus_tooltips` | PopupMenu 面板、菜单项 hover、分隔线、MenuBar 三态、深色 Tooltip |
| `09_icons` | 关闭、勾选、四向箭头、加/减、设置、音量/静音、全屏、暂停/播放、主页、返回/前进、刷新、雪花、星、锁、眼睛、垃圾桶、菜单、搜索 |
| `10_decorations` | 焦点环、雪线分隔、冰柱分隔、雪花角饰、雪花缎带标题条 |

`LinkButton`、`TextureButton`、`FileDialog`、`ColorPicker` 等没有单独画皮：复用按钮、面板、输入框和图标即可；`CodeEdit` 复用 TextEdit。

## 色板

| 名称 | 色值 | 用途 |
|---|---|---|
| Snow | `#EDF2F6` | 次级按钮、雪面 |
| Snow Hi | `#FBFDFF` | 高光、抓取球、文字 |
| Panel | `#F7FBFD` | 面板底 |
| Ice | `#AED9E8` | 主按钮、选中态、进度填充 |
| Ice Hover | `#C6E8F3` | 悬停 |
| Ice Deep | `#8FC6DC` | 按下、轨道 |
| Line | `#3D5464` | 主描边、图标 |
| Line Dark | `#243642` | 深描边/文字 |
| Warm | `#F5CE8E` | 焦点环、选中条 |
| Warm Deep | `#E9A25E` | 焦点/描边强调 |
| Red | `#C85A5A` | 危险按钮 |
| Disabled | `#C9D6DE` | 禁用 |
| Tooltip | `#3D5464` | 深色提示框 |

## 9-slice 与尺寸

`ui_manifest.json` 中每个资源包含：

```json
{
  "category": "01_buttons",
  "file": "button_primary_normal.png",
  "size": [192, 64],
  "nine_slice": [24, 20, 24, 20],
  "godot": "Button/styles/normal"
}
```

`nine_slice` 顺序为 **left, top, right, bottom**，直接填到 Godot 的 `StyleBoxTexture`：

- Texture Margin Left / Top / Right / Bottom
- Content Margin Left / Top / Right / Bottom 建议比纹理边距多 4–8 px

常用尺寸：

| 资源 | 原生尺寸 | 9-slice（左/上/右/下） |
|---|---|---|
| 标准按钮 | 192 × 64 | 24 / 20 / 24 / 20 |
| 小按钮 | 128 × 48 | 18 / 14 / 18 / 14 |
| 图标按钮 | 64 × 64 | 18 / 18 / 18 / 18 |
| 主面板 | 256 × 256 | 28 / 24 / 28 / 24 |
| 卡片 | 192 × 192 | 28 / 24 / 28 / 24 |
| LineEdit | 256 × 56 | 20 / 16 / 20 / 16 |
| Tab | 176 × 56 | 20 / 16 / 20 / 16 |
| ItemList 行 | 256 × 48 | 16 / 12 / 16 / 12 |
| 进度条 | 256 × 32 | 12 / 8 / 12 / 8 |

> 图标、CheckBox、CheckButton、RadioButton、抓取球是**普通 Texture**，不要设 9-slice。

## Godot 4 映射

### Button

```
styles/normal   → 01_buttons/button_primary_normal.png
styles/hover    → 01_buttons/button_primary_hover.png
styles/pressed  → 01_buttons/button_primary_pressed.png
styles/disabled → 01_buttons/button_primary_disabled.png
styles/focus    → 10_decorations/focus_ring.png
```

- 字体色 `#243642`；危险按钮用 `#FBFDFF`。
- 图片本身不带文字，`Button.text` 正常写。
- 主按钮用 primary，次要操作用 secondary，取消/返回用 ghost 或 secondary，退出/删除用 danger。

### Panel / PanelContainer

```
PanelContainer/styles/panel → 02_panels/panel_main.png
Panel/styles/panel          → 02_panels/panel_card.png
PopupPanel/styles/panel     → 02_panels/panel_popup.png
AcceptDialog/styles/panel   → 02_panels/panel_dialog.png
```

### LineEdit / TextEdit / SpinBox

```
LineEdit/styles/normal    → 03_text_inputs/line_edit_normal.png
LineEdit/styles/focus     → 03_text_inputs/line_edit_focus.png
LineEdit/styles/read_only → 03_text_inputs/line_edit_disabled.png
TextEdit/styles/normal    → 03_text_inputs/text_edit_normal.png
TextEdit/styles/focus     → 03_text_inputs/text_edit_focus.png
```

### CheckBox / CheckButton / RadioButton / OptionButton

```
CheckBox/icons/unchecked          → 04_selection_controls/checkbox_off.png
CheckBox/icons/checked            → 04_selection_controls/checkbox_on.png
CheckBox/icons/unchecked_disabled → 04_selection_controls/checkbox_disabled.png
CheckButton/icons/unchecked       → 04_selection_controls/checkbutton_off.png
CheckButton/icons/checked         → 04_selection_controls/checkbutton_on.png
OptionButton/styles/normal        → 04_selection_controls/option_button_normal.png
```

- 图标原生 40 / 88 px，可在 Theme 里缩放；CheckBox 建议 20–28 px。
- RadioButton 可用 `radio_off/on` 作为 CheckBox 图标，并设置 `ButtonGroup`。

### Slider / ProgressBar / ScrollBar

```
HSlider/styles/slider           → 05_sliders_progress/slider_track.png
HSlider/icons/grabber           → 05_sliders_progress/slider_grabber.png
HSlider/icons/grabber_highlight → 05_sliders_progress/slider_grabber_hover.png
VSlider/styles/slider           → 05_sliders_progress/vslider_track.png
ProgressBar/styles/background   → 05_sliders_progress/progress_bg.png
ProgressBar/styles/fill         → 05_sliders_progress/progress_fill.png
VScrollBar/styles/scroll        → 05_sliders_progress/scroll_track_v.png
VScrollBar/styles/grabber       → 05_sliders_progress/scroll_grabber_v.png
```

- 进度条填充是 9-slice，部分填充会拉伸；两端圆角保持不变。
- ScrollBar 的 `grabber_highlight` / `grabber_pressed` 可复用同一 grabber 加 modulate。

### TabBar / TabContainer

```
TabBar/styles/tab_selected   → 06_tabs/tab_selected.png
TabBar/styles/tab_unselected → 06_tabs/tab_normal.png
TabBar/styles/tab_hovered    → 06_tabs/tab_hover.png
TabBar/styles/tab_disabled   → 06_tabs/tab_disabled.png
TabContainer/styles/panel    → 06_tabs/tab_panel.png
```

### ItemList / Tree

```
ItemList/styles/panel   → 02_panels/panel_popup.png
ItemList/styles/selected→ 07_lists_trees/item_selected.png
ItemList/styles/hovered → 07_lists_trees/item_hover.png
ItemList/styles/cursor  → 07_lists_trees/item_normal.png
Tree/styles/selected    → 07_lists_trees/tree_item_selected.png
Tree/styles/hovered     → 07_lists_trees/tree_item_hover.png
Tree/icons/arrow_collapsed → 07_lists_trees/tree_branch_closed.png
Tree/icons/arrow           → 07_lists_trees/tree_branch_open.png
```

### PopupMenu / MenuBar / Tooltip

```
PopupMenu/styles/panel     → 08_menus_tooltips/menu_panel.png
PopupMenu/styles/hover     → 08_menus_tooltips/menu_item_hover.png
PopupMenu/styles/separator → 08_menus_tooltips/menu_separator.png
MenuBar/styles/normal      → 08_menus_tooltips/menubar_normal.png
MenuBar/styles/hover       → 08_menus_tooltips/menubar_hover.png
TooltipPanel/styles/panel  → 08_menus_tooltips/tooltip_panel.png
```

Tooltip 面板是深色底，文字色用 `#FBFDFF`。

## 导入设置

- **Filter**：On（UI 缩放需要平滑）
- **Mipmaps**：Off（2D UI 不需要）
- **Compression**：Lossless
- 图标可用 `modulate` 改成白色/暖色，不需要为每种颜色单独出图。
- PNG 原生尺寸按 1x UI 设计；1440p/4K 下可放大，9-slice 不会糊边。

## 字体建议

资产不含字体。建议用圆润的中文字体：

- 思源黑体 / Noto Sans SC（Medium）
- 资源圆体 / Resource Han Rounded
- 阿里巴巴普惠体

字号参考：标题 32–40，按钮 18–22，正文 16–18，Tooltip 15–17。字体色 `#243642`，禁用色 `#8FA6B4`。

## 说明

- 没有把中文/英文文字烘焙进 PNG，换字体或本地化时无需返工。
- 图标是深蓝色（`#3D5464`）单色；浅色状态在 Godot 里用 `modulate`。
- 面板/按钮的阴影已烘焙在 PNG 里；不需要阴影时可用 pressed/ghost 变体或裁掉底部 4 px。
- 没有附带 `.tres` 主题文件；按上面的映射建好 StyleBoxTexture 即可复用。`ui_manifest.json` 可作为批量导入脚本的数据源。
