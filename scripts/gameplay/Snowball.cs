using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>雪球投射物：沿朝向直线飞行，命中或超时后消失。</summary>
    public partial class Snowball : Node3D
    {
        [Export] public float Speed { get; set; } = 16f;
        [Export] public float Lifetime { get; set; } = 2.2f;

        private float _age;

        public override void _PhysicsProcess(double delta)
        {
            var dt = (float)delta;
            _age += dt;

            GlobalPosition += -GlobalTransform.Basis.Z * Speed * dt;
            Rotation += new Vector3(dt * 8f, 0f, 0f);

            if (_age >= Lifetime)
            {
                QueueFree();
            }
        }
    }
}
