using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>受击伤害数字：从角色身体飞出，受重力影响并逐渐缩小、淡出。</summary>
    public partial class DamageNumberFx : Label3D
    {
        [Export] public float Lifetime { get; set; } = 0.8f;
        [Export] public float Gravity { get; set; } = -7.5f;

        private Vector3 _velocity;
        private float _age;
        private float _initialScale = 1f;
        private Color _baseModulate;
        private Color _baseOutline;

        public static DamageNumberFx Spawn(Node context, float amount, Vector3 worldPosition)
        {
            if (context == null || !context.IsInsideTree() || amount <= 0f)
            {
                return null;
            }

            var scene = GD.Load<PackedScene>("res://scenes/vfx/combat/damageNumberFx.tscn");
            if (scene == null)
            {
                return null;
            }

            var parent = context.GetTree()?.CurrentScene;
            if (parent == null)
            {
                parent = context.GetParent();
            }

            if (parent == null)
            {
                return null;
            }

            var number = scene.Instantiate<DamageNumberFx>();
            parent.AddChild(number);
            number.Setup(amount, worldPosition);
            return number;
        }

        public void Setup(float amount, Vector3 worldPosition)
        {
            Text = Mathf.Max(1, Mathf.RoundToInt(amount)).ToString();
            GlobalPosition = worldPosition + new Vector3(
                (float)GD.RandRange(-0.12, 0.12),
                (float)GD.RandRange(-0.08, 0.16),
                (float)GD.RandRange(-0.12, 0.12));

            _velocity = new Vector3(
                (float)GD.RandRange(-1.25, 1.25),
                (float)GD.RandRange(2.7, 3.6),
                (float)GD.RandRange(-1.25, 1.25));
            _initialScale = (float)GD.RandRange(0.95, 1.1);
            Scale = Vector3.One * _initialScale;
            _baseModulate = Modulate;
            _baseOutline = OutlineModulate;
            _age = 0f;
        }

        public override void _Process(double delta)
        {
            var dt = (float)delta;
            _age += dt;

            _velocity.Y += Gravity * dt;
            GlobalPosition += _velocity * dt;

            var t = Mathf.Clamp(_age / Mathf.Max(Lifetime, 0.05f), 0f, 1f);
            var ease = 1f - Mathf.Pow(1f - t, 2f);
            Scale = Vector3.One * Mathf.Lerp(_initialScale, _initialScale * 0.42f, ease);

            var alpha = 1f - t;
            Modulate = new Color(_baseModulate.R, _baseModulate.G, _baseModulate.B, _baseModulate.A * alpha);
            OutlineModulate = new Color(_baseOutline.R, _baseOutline.G, _baseOutline.B, _baseOutline.A * alpha);

            if (_age >= Lifetime)
            {
                QueueFree();
            }
        }
    }
}
