using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 骑士踢命中专用雪花迸溅：只触发一次性雪花/冰晶粒子，不再绘制扩散光圈。
    /// </summary>
    public partial class KnightKickImpactFx : Node3D
    {
        [Export] public float Duration { get; set; } = 0.8f;

        private float _age;

        public override void _Ready()
        {
            foreach (var node in GetChildren())
            {
                if (node is GpuParticles3D particles)
                {
                    particles.Restart();
                    particles.Emitting = true;
                }
            }
        }

        public override void _Process(double delta)
        {
            _age += (float)delta;
            if (_age >= Duration)
            {
                QueueFree();
            }
        }
    }
}
