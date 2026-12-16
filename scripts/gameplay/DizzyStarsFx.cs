using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 角色眩晕时头顶的旋转星星：使用 dizzyStars 模型自带的 dizzyStarsSpin 动画，
    /// 出现时透明度渐入，起身后渐隐。
    /// </summary>
    public partial class DizzyStarsFx : Node3D
    {
        [Export] public float FadeInTime { get; set; } = 0.28f;
        [Export] public float FadeOutTime { get; set; } = 0.5f;
        [Export] public float ModelScale { get; set; } = 3.0f;
        [Export] public float Height { get; set; } = 2.4f;

        private PlayerController _player;
        private readonly System.Collections.Generic.List<GeometryInstance3D> _geometries = new();
        private AnimationPlayer _animation;
        private float _alpha;

        public override void _Ready()
        {
            _player = GetParent() as PlayerController;

            if (GetNodeOrNull<Node3D>("Model") is { } model)
            {
                model.Scale = Vector3.One * ModelScale;
                model.Position = new Vector3(0f, Height, 0f);
            }

            _animation = FindChild("AnimationPlayer", true, false) as AnimationPlayer;
            if (_animation != null && _animation.HasAnimation("dizzyStarsSpin"))
            {
                var animation = _animation.GetAnimation("dizzyStarsSpin");
                if (animation != null)
                {
                    animation.LoopMode = Animation.LoopModeEnum.Linear;
                }

                _animation.Play("dizzyStarsSpin");
            }

            foreach (var node in FindChildren("*", "GeometryInstance3D", true, false))
            {
                if (node is GeometryInstance3D geometry)
                {
                    _geometries.Add(geometry);
                }
            }

            ApplyAlpha(0f);
            Visible = false;
        }

        public override void _Process(double delta)
        {
            if (_player == null || !IsInstanceValid(_player))
            {
                return;
            }

            var target = _player.IsDazed ? 1f : 0f;
            var fadeTime = _player.IsDazed ? FadeInTime : FadeOutTime;
            _alpha = Mathf.MoveToward(_alpha, target, (float)delta / Mathf.Max(fadeTime, 0.01f));

            ApplyAlpha(_alpha);
            Visible = _alpha > 0.001f;
        }

        private void ApplyAlpha(float alpha)
        {
            var transparency = 1f - Mathf.Clamp(alpha, 0f, 1f);
            foreach (var geometry in _geometries)
            {
                if (geometry != null && IsInstanceValid(geometry))
                {
                    geometry.Transparency = transparency;
                }
            }
        }
    }
}
