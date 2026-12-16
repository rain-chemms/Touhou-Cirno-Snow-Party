using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>训练人偶：不会移动，可被雪球/近战命中并扣血。</summary>
    public partial class TrainingDummy : Node3D
    {
        [Export] public float MaxHealth { get; set; } = 300f;
        [Export] public float HitFlashTime { get; set; } = 0.12f;
        [Export] public float RespawnTime { get; set; } = 2.0f;

        public float Health { get; private set; }
        public bool IsDead => Health <= 0f;

        private MeshInstance3D[] _meshes = System.Array.Empty<MeshInstance3D>();
        private float _flashTimer;
        private float _hitCount;

        public override void _Ready()
        {
            Health = MaxHealth;
            AddToGroup("trainingDummy");
            CreateHitboxes();

            var list = new System.Collections.Generic.List<MeshInstance3D>();
            foreach (var node in FindChildren("*", "MeshInstance3D", true, false))
            {
                if (node is MeshInstance3D mesh)
                {
                    list.Add(mesh);
                }
            }

            _meshes = list.ToArray();
            CreateHealthBar();
        }

        private void CreateHealthBar()
        {
            var scene = GD.Load<PackedScene>("res://scenes/ui/hud/characterHealthBar.tscn");
            if (scene == null)
            {
                return;
            }

            var bar = scene.Instantiate<CanvasLayer>();
            bar.Name = "HealthBar";
            AddChild(bar);
        }

        public override void _Process(double delta)
        {
            if (_flashTimer <= 0f)
            {
                return;
            }

            _flashTimer -= (float)delta;
            if (_flashTimer <= 0f)
            {
                SetTint(Colors.White);
            }
        }

        /// <summary>受到伤害；返回是否被击倒。</summary>
        private void CreateHitboxes()
        {
            AddHitbox("head", 1.5f, new SphereShape3D { Radius = 0.22f }, new Vector3(0f, 1.45f, 0f));
            AddHitbox("body", 1f, new CapsuleShape3D { Radius = 0.3f, Height = 0.9f }, new Vector3(0f, 0.85f, 0f));
        }

        private void AddHitbox(string part, float multiplier, Shape3D shape, Vector3 offset)
        {
            var area = new Hitbox
            {
                Name = part == "head" ? "HeadHitbox" : "BodyHitbox",
                PartName = part,
                DamageMultiplier = multiplier,
                Owner3D = this,
            };
            var collision = new CollisionShape3D
            {
                Name = part == "head" ? "HeadShape" : "BodyShape",
                Shape = shape,
                Position = offset,
            };
            area.AddChild(collision);
            AddChild(area);
        }

        public void TakeDamage(float amount)
        {
            if (IsDead)
            {
                return;
            }

            Health = Mathf.Max(0f, Health - amount);
            if (amount > 0f)
            {
                DamageNumberFx.Spawn(this, amount, GlobalPosition + Vector3.Up * 1.05f);
            }

            _hitCount++;
            _flashTimer = HitFlashTime;
            SetTint(new Color(1f, 0.75f, 0.75f));

            GD.Print($"DUMMY hit dmg={amount} hp={Health}/{MaxHealth} hits={_hitCount}");

            if (IsDead)
            {
                GD.Print("DUMMY defeated");
                StartRespawn();
            }
        }

        /// <summary>被击倒后隐藏并等待复活，血量恢复满值。</summary>
        private async void StartRespawn()
        {
            SetVisible(false);
            await ToSignal(GetTree().CreateTimer(RespawnTime), SceneTreeTimer.SignalName.Timeout);

            Health = MaxHealth;
            SetVisible(true);
            GD.Print("DUMMY respawned hp=" + Health);
        }

        private void SetVisible(bool visible)
        {
            foreach (var mesh in _meshes)
            {
                if (mesh != null)
                {
                    mesh.Visible = visible;
                }
            }
        }

        private void SetTint(Color color)
        {
            foreach (var mesh in _meshes)
            {
                if (mesh != null)
                {
                    mesh.SetInstanceShaderParameter("tint", color);
                }
            }
        }
    }
}
