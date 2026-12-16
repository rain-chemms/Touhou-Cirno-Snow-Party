using Godot;

namespace CirnoSnowParty.UI
{
    /// <summary>
    /// 暂停面板内的人偶控制按钮轨道：按 panelCurve 的 S 型左边缘逐行计算 x 偏移，
    /// 每个按钮都与曲线保持固定间距，沿 S 边依次排列。
    /// </summary>
    public partial class PauseBotRail : Control
    {
        [Export] public float CurveGap { get; set; } = 26f;
        [Export] public float TitleY { get; set; } = 420f;
        [Export] public float FirstButtonY { get; set; } = 467f;
        [Export] public float ButtonSpacing { get; set; } = 8f;
        [Export] public float ButtonHeight { get; set; } = 54f;
        [Export] public float ButtonWidth { get; set; } = 336f;

        private static readonly string[] ButtonNames =
        {
            "AttackToggle", "ChargeToggle", "MoveToggle", "ResetButton", "RangedCycle", "MeleeCycle", "SpellCycle",
        };

        private Texture2D _curveTexture;
        private Image _curveImage;

        public override void _Ready()
        {
            _curveTexture = GD.Load<Texture2D>("res://gameAsset/textures/ui/hud/panelCurve.png");
            _curveImage = _curveTexture?.GetImage();

            Resized += Arrange;
            VisibilityChanged += Arrange;
            CallDeferred(nameof(Arrange));
        }

        private void Arrange()
        {
            var panel = GetParent<Control>();
            if (panel == null)
            {
                return;
            }

            if (_curveImage == null)
            {
                return;
            }

            var origin = Position;

            if (GetNodeOrNull<Label>("BotTitle") is { } title)
            {
                var titleX = CurveBoundaryAtPanelY(TitleY) + CurveGap;
                title.Position = new Vector2(titleX - origin.X, TitleY - origin.Y);
                title.Size = new Vector2(ButtonWidth, 34f);
                title.HorizontalAlignment = HorizontalAlignment.Left;
            }

            var y = FirstButtonY;
            foreach (var buttonName in ButtonNames)
            {
                if (GetNodeOrNull<Control>(buttonName) is not { } button)
                {
                    continue;
                }

                // 按钮实际最小高度由主题/字体决定，按实际高度累加，避免重叠
                var height = Mathf.Max(ButtonHeight, button.GetCombinedMinimumSize().Y);
                var centerY = y + height * 0.5f;
                var x = CurveBoundaryAtPanelY(centerY) + CurveGap;

                button.Position = new Vector2(x - origin.X, y - origin.Y);
                button.Size = new Vector2(ButtonWidth, height);
                y += height + ButtonSpacing;
            }
        }

        /// <summary>查询暂停面板在给定 panel 局部 y 处，S 型曲线左边缘的 panel 局部 x。</summary>
        private float CurveBoundaryAtPanelY(float panelY)
        {
            var panel = GetParent<Control>();
            if (panel == null || _curveImage == null)
            {
                return 0f;
            }

            var panelHeight = Mathf.Max(panel.Size.Y, 1f);
            var panelWidth = Mathf.Max(panel.Size.X, 1f);

            var imageWidth = _curveImage.GetWidth();
            var imageHeight = _curveImage.GetHeight();

            float topMargin = 24f;
            float bottomMargin = 24f;
            float leftMargin = 186f;
            float rightMargin = 20f;

            if (panel.GetThemeStylebox("panel") is StyleBoxTexture style)
            {
                topMargin = style.TextureMarginTop;
                bottomMargin = style.TextureMarginBottom;
                leftMargin = style.TextureMarginLeft;
                rightMargin = style.TextureMarginRight;
            }

            // panel 局部 y → 贴图局部 y（九宫格上下边不缩放，中间区域拉伸）
            float textureY;
            if (panelY <= topMargin)
            {
                textureY = panelY;
            }
            else if (panelY >= panelHeight - bottomMargin)
            {
                textureY = imageHeight - bottomMargin + (panelY - (panelHeight - bottomMargin));
            }
            else
            {
                var panelMid = Mathf.Max(panelHeight - topMargin - bottomMargin, 1f);
                var textureMid = Mathf.Max(imageHeight - topMargin - bottomMargin, 1f);
                textureY = topMargin + (panelY - topMargin) / panelMid * textureMid;
            }

            var row = Mathf.Clamp(Mathf.RoundToInt(textureY), 0, imageHeight - 1);

            var boundary = 0f;
            for (var x = 0; x < imageWidth; x++)
            {
                if (_curveImage.GetPixel(x, row).A > 0.5f)
                {
                    boundary = x;
                    break;
                }
            }

            // 左侧曲线位于九宫格左边距内，按 1:1 映射到 panel 坐标
            if (boundary <= leftMargin)
            {
                return boundary;
            }

            var panelMidWidth = Mathf.Max(panelWidth - leftMargin - rightMargin, 1f);
            var textureMidWidth = Mathf.Max(imageWidth - leftMargin - rightMargin, 1f);
            return leftMargin + (boundary - leftMargin) / textureMidWidth * panelMidWidth;
        }
    }
}
