using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 冷冻冰雾终结时的纯 shader + 粒子爆散：冰雾球壳快速膨胀并淡出，粒子一次性冲出。
    /// 外层 holder 负责按爆炸半径缩放，本节点只负责 0.15→1 的收束动画和材质淡出。
    /// </summary>
    public partial class FreezingMistBurst : Node3D
    {
        [Export] public float Duration { get; set; } = 0.6f;
        [Export] public float StartScale { get; set; } = 0.12f;
        [Export] public float EndScale { get; set; } = 1.0f;

        private float _age;
        private ShaderMaterial? _shellMaterial;

        public override void _Ready()
        {
            if (GetNodeOrNull<MeshInstance3D>("BurstShell") is { } shell
                && shell.GetActiveMaterial(0) is ShaderMaterial material)
            {
                _shellMaterial = (ShaderMaterial)material.Duplicate();
                shell.MaterialOverride = _shellMaterial;
            }

            foreach (var node in FindChildren("*", "GpuParticles3D", true, false))
            {
                if (node is GpuParticles3D particles)
                {
                    particles.Restart();
                    particles.Emitting = true;
                }
            }

            Scale = Vector3.One * StartScale;
            ApplyVisual(0f);
        }

        public override void _Process(double delta)
        {
            _age += (float)delta;
            var t = Mathf.Clamp(_age / Mathf.Max(Duration, 0.01f), 0f, 1f);
            ApplyVisual(t);
            if (t >= 1f)
            {
                QueueFree();
            }
        }

        private void ApplyVisual(float t)
        {
            var eased = 1f - Mathf.Pow(1f - t, 3f);
            Scale = Vector3.One * Mathf.Lerp(StartScale, EndScale, eased);
            if (_shellMaterial != null)
            {
                _shellMaterial.SetShaderParameter("fade", 1f - Mathf.SmoothStep(0.42f, 1f, t));
            }
        }
    }
}
