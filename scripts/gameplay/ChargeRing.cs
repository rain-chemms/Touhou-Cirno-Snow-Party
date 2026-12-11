using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>蓄力环：围绕准星绘制外圈进度弧。</summary>
    public partial class ChargeRing : Control
    {
        public float Progress { get; set; }
        public float Radius { get; set; } = 34f;

        /// <summary>蓄力中的环颜色。</summary>
        public Color RingColor { get; set; } = new(0.35f, 0.85f, 1f);

        /// <summary>蓄满时的闪烁颜色。</summary>
        public Color FullColor { get; set; } = new(1f, 0.84f, 0.3f);

        /// <summary>进度弧自身闪烁（不影响底圈），用于过载衰减提示。</summary>
        public bool FlashProgress { get; set; }

        public override void _Ready()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            Size = new Vector2(Radius * 2f + 8f, Radius * 2f + 8f);
        }

        public override void _Process(double delta)
        {
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (Progress <= 0.001f)
            {
                return;
            }

            var center = Size / 2f;
            var width = 5f;
            var from = -Mathf.Pi / 2f;
            var to = from + Mathf.Tau * Mathf.Clamp(Progress, 0f, 1f);

            DrawArc(center, Radius, 0f, Mathf.Tau, 48, new Color(0f, 0.15f, 0.3f, 0.25f), width, true);

            var full = Progress >= 1f;
            var color = full ? FullColor : RingColor;

            if (full)
            {
                // 蓄满：亮度与线宽一起脉动，形成明显的闪烁提示
                var pulse = 0.5f + 0.5f * Mathf.Sin((float)Time.GetTicksMsec() * 0.012f);
                color.A = 0.55f + 0.45f * pulse;
                width += pulse * 2.5f;
            }

            if (FlashProgress)
            {
                // 过载衰减：只让进度弧的透明度闪烁，底圈保持常亮
                var flash = 0.5f + 0.5f * Mathf.Sin((float)Time.GetTicksMsec() * 0.02f);
                color.A = 0.25f + 0.75f * flash;
            }

            DrawArc(center, Radius, from, to, 48, color, width, true);

            if (full)
            {
                // 外圈再叠一层淡光晕
                DrawArc(center, Radius + 4f, 0f, Mathf.Tau, 48,
                    new Color(color.R, color.G, color.B, 0.18f + 0.22f * (1f - color.A)), 2f, true);
            }
        }
    }
}
