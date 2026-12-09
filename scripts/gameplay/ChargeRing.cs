using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>蓄力环：围绕准星绘制外圈进度弧。</summary>
    public partial class ChargeRing : Control
    {
        public float Progress { get; set; }
        public float Radius { get; set; } = 34f;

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
            var color = Progress >= 1f
                ? new Color(1f, 0.82f, 0.28f)
                : new Color(0.35f, 0.85f, 1f);
            DrawArc(center, Radius, from, to, 48, color, width, true);
        }
    }
}
