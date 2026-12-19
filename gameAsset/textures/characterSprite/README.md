# characterSprite

符卡播报用的角色 Cut-in 立绘。当前 `cirno.png` 已是正式 Cirno 全身立绘（用户提供，原图 1600×2400 透明底，已裁去透明边距）。

约定：
- 透明底 PNG，竖向构图，人物尽量顶满画布。
- UI 会以约 80% 透明度显示，不需要在图片里降低透明度。
- 目前同时兼容两种文件名：
  - `<角色 id>.png`，例如 `cirno.png`（当前使用）
  - `<角色 id>SpellCutin.png`，例如 `cirnoSpellCutin.png`（旧约定）
- UI 会优先匹配 `<角色 id>SpellCutin.png`，其次 `<角色 id>.png`，最后回退到 cirno 的对应文件。
- UI 会按框体等比适配；建议顶部/底部保留很少的透明边距。
