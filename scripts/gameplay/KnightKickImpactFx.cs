using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 骑士踢落地专用冰爆：水平冲击环扩散并淡出，同时触发一次性冰屑与闪光粒子。
    /// </summary>
    public partial class KnightKickImpactFx : Node3D
    {
        [Export] public float Duration { get; set; } = 0.5f;
        [Export] public float StartScale { get; set; } = 0.35f;
        [Export] public float EndScale { get; set; } = 1.12f;

        private float _age;
        private MeshInstance3D? _ring;
        private ShaderMaterial? _ringMaterial;

        public override void _Ready()
        {
            _ring = GetNodeOrNull<MeshInstance3D>("Ring");
            if (_ring != null && _ring.GetActiveMaterial(0) is ShaderMaterial material)
            {
                _ringMaterial = (ShaderMaterial)material.Duplicate();
                _ring.MaterialOverride = _ringMaterial;
            }

            foreach (var node in GetChildren())
            {
                if (node is GpuParticles3D particles)
                {
                    particles.Restart();
                    particles.Emitting = true;
                }
            }

            if (_ring != null)
            {
                _ring.Scale = Vector3.One * StartScale;
            }

            SetRingFade(1f);
        }

        public override void _Process(double delta)
        {
            _age += (float)delta;
            var t = Mathf.Clamp(_age / Mathf.Max(Duration, 0.01f), 0f, 1f);
            var eased = 1f - Mathf.Pow(1f - t, 3f);

            if (_ring != null)
            {
                _ring.Scale = Vector3.One * Mathf.Lerp(StartScale, EndScale, eased);
            }

            SetRingFade(1f - Mathf.SmoothStep(0.38f, 1f, t));

            if (t >= 1f)
            {
                QueueFree();
            }
        }

        private void SetRingFade(float fade)
        {
            if (_ringMaterial != null)
            {
                _ringMaterial.SetShaderParameter("fade", fade);
            }
        }
    }
}
