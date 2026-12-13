using Godot;

namespace CirnoSnowParty.UI
{
    /// <summary>
    /// 房间内的双方玩家列表：左右各一张 S 型面板。
    /// 右侧为蓝白（我方），左侧为水平镜像并染红（敌方），各支持最多 8 名玩家。
    /// </summary>
    public partial class RoomPlayerPanels : CanvasLayer
    {
        private const int MaxPlayers = 8;

        private float _panelWidth;
        private float _panelHeight;

        private Control _leftRoot;
        private Control _rightRoot;
        private Label[] _allyNames = new Label[MaxPlayers];
        private Image _curveImage;
        private Label[] _enemyNames = new Label[MaxPlayers];

        public override void _Ready()
        {
            Layer = 20;
            BuildWithCurrentViewport();

            // 窗口尺寸确定/变化时按真实视口重建，保证左右面板尺寸完全一致
            GetViewport().SizeChanged += BuildWithCurrentViewport;
        }

        private void BuildWithCurrentViewport()
        {
            foreach (var child in GetChildren())
            {
                RemoveChild(child);
                child.QueueFree();
            }

            Build();
            AnimateIn();
        }

        private void Build()
        {
            var viewport = GetViewport().GetVisibleRect().Size;

            // 两侧各占屏幕宽度约 1/3，高度铺满整个屏幕
            _panelWidth = viewport.X / 3f;
            _panelHeight = viewport.Y;

            var panelTexture = GD.Load<Texture2D>("res://gameAsset/textures/ui/hud/panelCurve.png");
            _curveImage ??= panelTexture.GetImage();

            _leftRoot = CreateSide("EnemySide", panelTexture, viewport, true);
            _rightRoot = CreateSide("AllySide", panelTexture, viewport, false);

            BuildColumn(_leftRoot, "敌方", new Color(0.72f, 0.20f, 0.22f), true, _enemyNames);
            BuildColumn(_rightRoot, "我方", new Color(0.12f, 0.30f, 0.48f), false, _allyNames);
        }

        private Control CreateSide(string name, Texture2D texture, Vector2 viewport, bool left)
        {
            var root = new Control
            {
                Name = name,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Position = new Vector2(left ? 0f : viewport.X - _panelWidth, 0f),
                Size = new Vector2(_panelWidth, _panelHeight),
                Modulate = new Color(1f, 1f, 1f, 0f),
            };
            AddChild(root);

            // S 型底板：九宫格拉伸，保留曲线原比例；左侧额外水平镜像
            var panel = new NinePatchRect
            {
                Texture = texture,
                PatchMarginLeft = 186,
                PatchMarginRight = 20,
                PatchMarginTop = 24,
                PatchMarginBottom = 24,
                AxisStretchHorizontal = NinePatchRect.AxisStretchMode.Stretch,
                AxisStretchVertical = NinePatchRect.AxisStretchMode.Stretch,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                Modulate = left ? new Color(1f, 0.52f, 0.52f) : new Color(0.92f, 0.98f, 1f),
                Position = Vector2.Zero,
                Size = new Vector2(_panelWidth, _panelHeight),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            root.AddChild(panel);

            if (left)
            {
                // 沿屏幕水平中轴线整体翻转（水平 + 垂直镜像），使左侧与右侧能对称拼合
                panel.Scale = new Vector2(-1f, -1f);
                panel.Position = new Vector2(_panelWidth, _panelHeight);
            }

            return root;
        }

        /// <summary>采样 panelCurve 的 alpha，求出九宫格拉伸后某高度处的曲线边界 x。</summary>
        private float CurveBoundaryAt(float yNorm, bool left)
        {
            if (_curveImage == null)
            {
                return left ? _panelWidth * 0.5f : _panelWidth * 0.4f;
            }

            var width = _curveImage.GetWidth();
            var height = _curveImage.GetHeight();

            // 左侧面板旋转了 180°，对应纹理纵向也要翻转
            var sampleY = Mathf.Clamp((int)((left ? 1f - yNorm : yNorm) * (height - 1)), 0, height - 1);

            var boundary = width - 1;
            for (var x = 0; x < width; x++)
            {
                if (_curveImage.GetPixel(x, sampleY).A > 0.5f)
                {
                    boundary = x;
                    break;
                }
            }

            const float leftPatch = 186f;
            const float rightPatch = 20f;
            var middleTex = Mathf.Max(1f, width - leftPatch - rightPatch);
            var middlePanel = Mathf.Max(0f, _panelWidth - leftPatch - rightPatch);

            var panelX = boundary <= leftPatch
                ? boundary
                : leftPatch + (boundary - leftPatch) / middleTex * middlePanel;

            return left ? _panelWidth - panelX : panelX;
        }

        private void BuildColumn(Control root, string title, Color titleColor, bool left, Label[] target)
        {
            // 文本区避开 S 曲线：右侧面板靠右，左侧镜像后靠左
            var textLeft = left ? 26f : _panelWidth * 0.40f;
            // 左侧镜像后平坦区在左边，文本宽度收窄避免压到 S 曲线
            var textWidth = left ? _panelWidth * 0.42f : _panelWidth - textLeft - 26f;

            // 左侧面板是 180° 翻转的，文字也要从底部开始排
            var titleY = left ? _panelHeight - 108f : 56f;
            var lineY = left ? _panelHeight - 140f : 122f;
            var rowStep = (_panelHeight - 240f) / MaxPlayers;

            var titleLabel = new Label
            {
                Text = title,
                Position = new Vector2(textLeft, titleY),
                Size = new Vector2(textWidth, 52f),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            titleLabel.AddThemeFontSizeOverride("font_size", 34);
            titleLabel.AddThemeColorOverride("font_color", titleColor);
            titleLabel.AddThemeColorOverride("font_shadow_color", new Color(1f, 1f, 1f, 0.55f));
            titleLabel.AddThemeConstantOverride("shadow_offset_x", 2);
            titleLabel.AddThemeConstantOverride("shadow_offset_y", 2);
            root.AddChild(titleLabel);

            var separator = new ColorRect
            {
                Color = new Color(titleColor.R, titleColor.G, titleColor.B, 0.45f),
                Position = new Vector2(textLeft + 24f, lineY),
                Size = new Vector2(textWidth - 48f, 2f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            root.AddChild(separator);

            for (var i = 0; i < MaxPlayers; i++)
            {
                // 敌方行整体上移，给下方标题与分隔线让位
                var rowY = left ? _panelHeight - 204f - i * rowStep : 168f + i * rowStep;

                // 沿 S 曲线边缘做阶梯排布：先算出该高度处曲线边界的 x
                var yNorm = Mathf.Clamp(rowY / _panelHeight, 0f, 1f);
                var curveX = CurveBoundaryAt(yNorm, left);
                // 左侧文字放在镜像曲线的左边（红色面板内），右侧放在曲线右边
                var rowX = left ? curveX - 300f - 18f : curveX + 18f;

                var row = new Label
                {
                    Text = $"{i + 1}. 等待加入…",
                    Position = new Vector2(rowX, rowY),
                    Size = new Vector2(300f, 46f),
                    // 右侧同样靠曲线对齐，保证两侧视觉间距一致
                    HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                };
                row.AddThemeFontSizeOverride("font_size", 26);
                row.AddThemeColorOverride("font_color", new Color(0.14f, 0.24f, 0.36f));
                root.AddChild(row);
                target[i] = row;
            }
        }

        /// <summary>填入玩家名（索引 0 起）。空位显示“等待加入…”。</summary>
        public void SetPlayers(string[] allies, string[] enemies)
        {
            Fill(_allyNames, allies);
            Fill(_enemyNames, enemies);
        }

        private static void Fill(Label[] rows, string[] names)
        {
            for (var i = 0; i < rows.Length; i++)
            {
                if (rows[i] == null)
                {
                    continue;
                }

                var name = names != null && i < names.Length && !string.IsNullOrEmpty(names[i])
                    ? names[i]
                    : null;
                rows[i].Text = name != null ? $"{i + 1}. {name}" : $"{i + 1}. 等待加入…";
            }
        }

        private void AnimateIn()
        {
            var viewport = GetViewport().GetVisibleRect().Size;
            var allyHome = new Vector2(viewport.X - _panelWidth, 0f);
            var enemyHome = new Vector2(0f, 0f);

            _rightRoot.Position = allyHome + new Vector2(_panelWidth + 40f, 0f);
            _leftRoot.Position = enemyHome - new Vector2(_panelWidth + 40f, 0f);

            var tween = CreateTween().SetParallel();
            tween.TweenProperty(_rightRoot, "position", allyHome, 0.45f)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(_leftRoot, "position", enemyHome, 0.45f)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(_rightRoot, "modulate:a", 1f, 0.25f);
            tween.TweenProperty(_leftRoot, "modulate:a", 1f, 0.25f);

            // 行条目依次淡入
            for (var i = 0; i < MaxPlayers; i++)
            {
                var ally = _allyNames[i];
                var enemy = _enemyNames[i];
                if (ally != null)
                {
                    ally.Modulate = new Color(1f, 1f, 1f, 0f);
                    CreateTween().TweenProperty(ally, "modulate:a", 1f, 0.22f).SetDelay(0.3f + i * 0.04f);
                }

                if (enemy != null)
                {
                    enemy.Modulate = new Color(1f, 1f, 1f, 0f);
                    CreateTween().TweenProperty(enemy, "modulate:a", 1f, 0.22f).SetDelay(0.3f + i * 0.04f);
                }
            }
        }
    }
}
