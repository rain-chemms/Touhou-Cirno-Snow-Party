using Godot;

namespace CirnoSnowParty.UI
{
    /// <summary>标题高光：把鼠标位置换算成 Label 本地坐标，驱动 shader 的局部提亮。</summary>
    public partial class TitleGlowFx : Label
    {
        [Export] public float GlowRadius { get; set; } = 170f;
        [Export] public float GlowStrength { get; set; } = 0.75f;

        private ShaderMaterial _material;

        public override void _Ready()
        {
            _material = Material as ShaderMaterial;
            if (_material == null)
            {
                SetProcess(false);
                return;
            }

            _material.SetShaderParameter("glow_radius", GlowRadius);
            _material.SetShaderParameter("glow_strength", GlowStrength);
        }

        public override void _Process(double delta)
        {
            if (_material == null)
            {
                return;
            }

            var inside = GetRect().HasPoint(GetLocalMousePosition());
            _material.SetShaderParameter(
                "mouse_local",
                inside ? GetLocalMousePosition() : new Vector2(-9999f, -9999f));
        }
    }
}
