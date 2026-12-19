using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>雪球弹体：平飞一段后下坠，命中/落地后播放消失动画与特效。</summary>
    public partial class Snowball : Node3D, IBotDodgeThreat
    {
        [Export] public float Speed { get; set; } = 16f;
        [Export] public float Lifetime { get; set; } = 2.2f;
        [Export] public float Damage { get; set; } = 10f;
        [Export] public Vector3 Velocity { get; set; } = Vector3.Zero;
        public PlayerController Shooter { get; set; }
        [Export] public float StraightDistance { get; set; } = 4.0f;
        [Export] public float Gravity { get; set; } = 9.8f;

        public bool IsThreatActive => !_dying;
        public bool RequiresMovementToAvoid => false;
        public Vector3 ThreatPosition => GlobalPosition;
        public Vector3 ThreatVelocity => Velocity;
        public Vector3 ThreatAcceleration => _travelled >= StraightDistance ? Vector3.Down * Gravity : Vector3.Zero;
        public float ThreatRadius => 0.7f;
        public float ThreatHorizon => 0.75f;

        private float _age;
        private float _travelled;
        private bool _dying;

        public override void _Ready()
        {
            AddToGroup("projectile");
        }

        public override void _PhysicsProcess(double delta)
        {
            if (_dying)
            {
                return;
            }

            var dt = (float)delta;
            _age += dt;

            if (_age >= Lifetime)
            {
                Die(false, false);   // 自然消散：不发声
                return;
            }

            if (Velocity == Vector3.Zero)
            {
                Velocity = -GlobalTransform.Basis.Z * Speed;
            }

            // 前段直线飞行：不施加重力，但保留竖直速度（保证沿瞄准方向直线飞）
            if (_travelled >= StraightDistance)
            {
                Velocity += new Vector3(0f, -Gravity * dt, 0f);
            }

            var next = GlobalPosition + Velocity * dt;
            _travelled += new Vector3(Velocity.X, 0f, Velocity.Z).Length() * dt;

            // 射线检测：撞到场景物或命中受击盒
            var query = PhysicsRayQueryParameters3D.Create(GlobalPosition, next);
            query.CollideWithAreas = true;
            query.Exclude = BuildInvulnerableExclude();
            var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);

            if (hit.Count > 0)
            {
                GlobalPosition = (Vector3)hit["position"];
                var collider = hit["collider"].As<GodotObject>() as Node;
                var dummy = FindDummy(collider);
                var playerTarget = FindPlayerTarget(collider);
                var headshot = false;

                if (dummy != null)
                {
                    headshot = GlobalPosition.Y - dummy.GlobalPosition.Y >= 1.25f;
                    var damage = Damage * (headshot ? 1.5f : 1f);
                    dummy.TakeDamage(damage);
                    Shooter?.AddPowerFromDamage(damage);
                }
                else if (playerTarget != null)
                {
                    headshot = GlobalPosition.Y - playerTarget.GlobalPosition.Y >= 1.25f;
                    var damage = Damage * (headshot ? 1.5f : 1f);
                    playerTarget.TakeDamage(damage, GlobalPosition, 2.5f);
                    Shooter?.AddPowerFromDamage(damage);
                }

                Die(headshot);
                return;
            }

            GlobalPosition = next;

            if (GlobalPosition.Y <= 0.15f)
            {
                Die(false);
            }
        }

        /// <summary>命中音效：一次性播放，播完自动回收。</summary>
        private void PlayHitSfx()
        {
            var stream = GD.Load<AudioStream>("res://gameAsset/audios/sfx/weapon/snowball/snowball_hit.ogg");
            if (stream == null)
            {
                return;
            }

            var player = new AudioStreamPlayer3D
            {
                Name = "HitSfx",
                Bus = "SFX",
                Stream = stream,
                UnitSize = 6f,
                MaxDistance = 32f,
                VolumeDb = 10f + Mathf.LinearToDb(Mathf.Max(Scale.X, 0.5f)),   // 体积越大越响
            };
            GetParent().AddChild(player);
            player.GlobalPosition = GlobalPosition;
            player.Play();
            player.Finished += () => { if (IsInstanceValid(player)) player.QueueFree(); };
        }

        private static TrainingDummy FindDummy(Node node)
        {
            while (node != null)
            {
                if (node is TrainingDummy dummy)
                {
                    return dummy;
                }

                node = node.GetParent();
            }

            return null;
        }

        private PlayerController FindPlayerTarget(Node node)
        {
            while (node != null)
            {
                if (node is PlayerController pc && pc != Shooter && !pc.IsDead && !pc.IsInvulnerable)
                {
                    return pc;
                }

                node = node.GetParent();
            }

            return null;
        }

        /// <summary>收集翻滚/倒地起身保护中的角色刚体与受击盒 RID，让雪球直接穿过。</summary>
        private Godot.Collections.Array<Rid> BuildInvulnerableExclude()
        {
            var exclude = new Godot.Collections.Array<Rid>();
            foreach (var group in new[] { "player", "trainingDummy" })
            {
                foreach (var node in GetTree().GetNodesInGroup(group))
                {
                    if (node is not PlayerController pc || !pc.IsInvulnerable)
                    {
                        continue;
                    }

                    exclude.Add(pc.GetRid());
                    foreach (var child in pc.GetChildren())
                    {
                        if (child is Hitbox hitbox)
                        {
                            exclude.Add(hitbox.GetRid());
                        }
                    }
                }
            }

            return exclude;
        }

        /// <summary>消失：生成特效 + 缩小淡出。</summary>
        private void Die(bool headshot, bool withSound = true)
        {
            if (_dying)
            {
                return;
            }

            _dying = true;
            Velocity = Vector3.Zero;

            if (withSound)
            {
                PlayHitSfx();   // 命中敌人 / 障碍物 / 落地都触发
            }

            SpawnHitEffect(headshot);

            var tween = CreateTween().SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Back);
            tween.TweenProperty(this, "scale", new Vector3(0.02f, 0.02f, 0.02f), 0.16f);
            tween.TweenCallback(Callable.From(QueueFree));
        }

        private void SpawnHitEffect(bool headshot)
        {
            var paths = new[]
            {
                "res://scenes/vfx/snowEffect/snowHitSplash.tscn",
                "res://scenes/vfx/snowEffect/snowImpactStar.tscn",
                "res://scenes/vfx/snowEffect/snowPuff.tscn",
            };
            var scene = GD.Load<PackedScene>(paths[(int)(GD.Randi() % (uint)paths.Length)]);
            if (scene == null)
            {
                return;
            }

            var fx = scene.Instantiate<Node3D>();
            if (headshot && fx.GetNodeOrNull<SnowEffectTint>("Tint") is { } tint)
            {
                tint.Gold = true;      // 爆头：浅金色
            }

            GetParent().AddChild(fx);
            fx.GlobalPosition = GlobalPosition;

        }
    }
}
