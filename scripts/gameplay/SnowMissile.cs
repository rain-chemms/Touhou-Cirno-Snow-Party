using System;
using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>雪导弹：直线飞行、持续加速、旋转，命中或到达最远距离后爆炸造成范围伤害。</summary>
    public partial class SnowMissile : Node3D, IBotDodgeThreat
    {
        [Export] public float StartSpeed { get; set; } = 6f;
        [Export] public float Acceleration { get; set; } = 26f;
        [Export] public float MaxDistance { get; set; } = 18f;
        [Export] public float ExplosionRadius { get; set; } = 3f;
        [Export] public float Damage { get; set; } = 40f;
        [Export] public Vector3 SpinAxis { get; set; } = Vector3.Forward;
        [Export] public float SpinSpeed { get; set; } = 10f;
        [Export] public float ProbeRadius { get; set; } = 0.28f;   // 扫掠球半径（防高速穿透）
        /// <summary>必杀技弹体使用：不伤害同阵营角色，也不被同阵营受击盒提前引爆。</summary>
        [Export] public bool IgnoreAllies { get; set; }

        /// <summary>爆炸结算完成、节点销毁前触发；必杀技可借此生成二次破片。</summary>
        public event Action<SnowMissile>? Exploded;

        public Vector3 Direction { get; set; } = Vector3.Forward;
        public PlayerController Shooter { get; set; }
        public Vector3 CurrentVelocity => _exploded ? Vector3.Zero : Direction.Normalized() * _speed;

        public bool IsThreatActive => !_exploded;
        public bool RequiresMovementToAvoid => true;
        public Vector3 ThreatPosition => GlobalPosition;
        public Vector3 ThreatVelocity => CurrentVelocity;
        public Vector3 ThreatAcceleration => Direction.Normalized() * Acceleration;
        public float ThreatRadius => ExplosionRadius + 0.35f;
        public float ThreatHorizon => 1.1f;

        private float _speed;
        private float _travelled;
        private bool _exploded;
        private SphereShape3D _probe;

        public override void _Ready()
        {
            AddToGroup("projectile");
            _speed = StartSpeed;
            _probe = new SphereShape3D { Radius = ProbeRadius };
            AlignToFlightDirection();
        }

        /// <summary>
        /// 让冰锥弹尖端（模型本地 +Z）朝向当前飞行方向；兼容近乎垂直的瞄准方向。
        /// 在 _Ready 时对齐一次，之后只绕本地轴向旋转，不会把尖端转偏。
        /// </summary>
        public void AlignToFlightDirection()
        {
            var forward = Direction;
            if (forward.LengthSquared() < 0.0001f)
            {
                return;
            }

            forward = forward.Normalized();
            var referenceUp = Mathf.Abs(forward.Dot(Vector3.Up)) > 0.98f ? Vector3.Forward : Vector3.Up;
            var right = referenceUp.Cross(forward);
            if (right.LengthSquared() < 0.0001f)
            {
                right = Vector3.Right;
            }

            right = right.Normalized();
            var modelUp = forward.Cross(right).Normalized();
            var currentScale = GlobalBasis.Scale;
            GlobalBasis = new Basis(right, modelUp, forward).Scaled(currentScale);
        }

        public override void _PhysicsProcess(double delta)
        {
            if (_exploded)
            {
                return;
            }

            var dt = (float)delta;
            _speed += Acceleration * dt;

            var step = _speed * dt;
            var motion = Direction.Normalized() * step;

            var from = GlobalPosition;
            var to = from + motion;

            // ① 射线：细长目标/薄墙
            // 翻滚中的角色：导弹本体穿过，不触发直击/提前爆炸；之后的爆炸冲击波范围伤害仍会命中
            var rollingExclude = BuildRollingExclude();

            var ray = PhysicsRayQueryParameters3D.Create(from, to);
            ray.CollideWithAreas = true;
            ray.CollideWithBodies = true;
            ray.Exclude = rollingExclude;
            var rayHit = GetWorld3D().DirectSpaceState.IntersectRay(ray);
            if (rayHit.Count > 0)
            {
                GlobalPosition = rayHit["position"].AsVector3();
                var rayNode = rayHit["collider"].As<GodotObject>() as Node;
                Explode(FindDummy(rayNode), FindPlayerTarget(rayNode));
                return;
            }

            // ② 球体扫掠：防止高速穿透（CCD）
            var sweep = new PhysicsShapeQueryParameters3D
            {
                Shape = _probe,
                Transform = new Transform3D(Basis.Identity, from),
                Motion = motion,
                CollideWithAreas = true,
                CollideWithBodies = true,
                Exclude = rollingExclude,
            };
            var rest = GetWorld3D().DirectSpaceState.GetRestInfo(sweep);
            if (rest.Count > 0)
            {
                GlobalPosition = rest["point"].AsVector3();
                // GetRestInfo 的字典不保证包含 collider 字段；这里直接按范围结算
                Explode(null, null);
                return;
            }

            GlobalPosition = to;
            _travelled += step;
            RotateObjectLocal(SpinAxis.Normalized(), dt * SpinSpeed);

            // ③ 兜底：贴近目标 / 落地即引爆
            foreach (var node in GetTree().GetNodesInGroup("trainingDummy"))
            {
                if (node is TrainingDummy dummy && !dummy.IsDead &&
                    dummy.GlobalPosition.DistanceTo(GlobalPosition) <= ExplosionRadius * 0.6f)
                {
                    Explode(dummy);
                    return;
                }

                if (node is PlayerController pc && pc != Shooter && !pc.IsDead && !IsAlly(pc) &&
                    pc.GlobalPosition.DistanceTo(GlobalPosition) <= ExplosionRadius * 0.6f)
                {
                    Explode(null, pc);
                    return;
                }
            }

            if (GlobalPosition.Y <= 0.2f)
            {
                Explode(null);
                return;
            }

            if (_travelled >= MaxDistance)
            {
                Explode(null);
            }
        }

        /// <summary>收集翻滚无敌角色的刚体与受击盒 RID，让导弹本体直接穿过。</summary>
        private Godot.Collections.Array<Rid> BuildRollingExclude()
        {
            var exclude = new Godot.Collections.Array<Rid>();
            foreach (var group in new[] { "player", "trainingDummy" })
            {
                foreach (var node in GetTree().GetNodesInGroup(group))
                {
                    if (node is not PlayerController pc)
                    {
                        continue;
                    }

                    if (!pc.IsInvulnerable && !IsAlly(pc))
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

        private bool IsAlly(PlayerController pc)
        {
            // 训练 Bot 与可操控角色互为敌方，即使 TeamSide 相同也不按友军过滤。
            return IgnoreAllies && Shooter != null && IsInstanceValid(Shooter) && !Shooter.IsHostileTo(pc);
        }

        private PlayerController FindPlayerTarget(Node node)
        {
            while (node != null)
            {
                if (node is PlayerController pc && pc != Shooter && !pc.IsDead && !pc.IsInvulnerable && !IsAlly(pc))
                {
                    return pc;
                }

                node = node.GetParent();
            }

            return null;
        }

        private void Explode(TrainingDummy directHit, PlayerController directPlayer = null)
        {
            if (_exploded)
            {
                return;
            }

            _exploded = true;

            // 翻滚中的目标不会被导弹本体直击，但仍在爆炸半径内时由后面的冲击波逻辑结算
            if (directPlayer != null && directPlayer.IsInvulnerable)
            {
                directPlayer = null;
            }

            // 直接命中的目标必定吃满伤害（避免贴脸时被半径判定漏掉）
            if (directHit != null && !directHit.IsDead)
            {
                directHit.TakeDamage(Damage);
                Shooter?.AddPowerFromDamage(Damage);
            }

            if (directPlayer != null && !directPlayer.IsDead)
            {
                directPlayer.TakeDamage(Damage, GlobalPosition, 9f, true, 2.6f);
                Shooter?.AddPowerFromDamage(Damage);
            }

            foreach (var node in GetTree().GetNodesInGroup("trainingDummy"))
            {
                if (node is TrainingDummy dummy && !dummy.IsDead && dummy != directHit)
                {
                    // 以角色碰撞体重心为球心计算球形范围
                    var center = dummy.GlobalPosition + new Vector3(0f, 0.75f, 0f);
                    if (center.DistanceTo(GlobalPosition) <= ExplosionRadius)
                    {
                        dummy.TakeDamage(Damage);
                        Shooter?.AddPowerFromDamage(Damage);
                    }
                }
                else if (node is PlayerController pc && pc != Shooter && !pc.IsDead && pc != directPlayer && !IsAlly(pc))
                {
                    var center = pc.GlobalPosition + new Vector3(0f, 0.75f, 0f);
                    var distance = center.DistanceTo(GlobalPosition);
                    if (distance <= ExplosionRadius)
                    {
                        var force = Mathf.Lerp(10f, 4f, Mathf.Clamp(distance / Mathf.Max(ExplosionRadius, 0.01f), 0f, 1f));
                        if (!pc.IsKnockdownInvulnerable)
                        {
                            pc.TakeDamage(Damage, GlobalPosition, force, true, 2.6f);
                            Shooter?.AddPowerFromDamage(Damage);
                        }
                    }
                }
            }

            foreach (var node in GetTree().GetNodesInGroup("player"))
            {
                if (node is not PlayerController pc || pc == Shooter || pc.IsDead || pc == directPlayer || IsAlly(pc))
                {
                    continue;
                }

                var center = pc.GlobalPosition + new Vector3(0f, 0.75f, 0f);
                var distance = center.DistanceTo(GlobalPosition);
                if (distance <= ExplosionRadius)
                {
                    var force = Mathf.Lerp(10f, 4f, Mathf.Clamp(distance / Mathf.Max(ExplosionRadius, 0.01f), 0f, 1f));
                    if (!pc.IsKnockdownInvulnerable)
                    {
                        pc.TakeDamage(Damage, GlobalPosition, force, true, 2.6f);
                        Shooter?.AddPowerFromDamage(Damage);
                    }
                }
            }

            foreach (var node in GetTree().GetNodesInGroup("ultimateIceCurlStone"))
            {
                if (node is UltimateIceCurlStone stone && IsInstanceValid(stone))
                {
                    var delta = stone.GlobalPosition - GlobalPosition;
                    delta.Y = 0f;
                    if (delta.LengthSquared() <= ExplosionRadius * ExplosionRadius * 1.3f)
                    {
                        var pushDirection = delta.LengthSquared() < 0.001f ? Vector3.Right : delta.Normalized();
                        stone.ApplyAttackPush(Shooter, pushDirection, 2f);
                    }
                }
            }

            PlayBoomSfx();
            SpawnBlastSphere();
            SpawnBurstParticles();
            SpawnExplosionVfx();
            DetachTrail();
            if (Shooter != null && IsInstanceValid(Shooter) && Shooter.UltimateDebugSmoke)
            {
                GD.Print($"[UltimateSmoke] snowMissileExplode damage={Damage:0.0} radius={ExplosionRadius:0.0} direct={(directPlayer != null || directHit != null)}");
            }

            Exploded?.Invoke(this);
            QueueFree();
        }

        /// <summary>爆炸音效：一次性播放。</summary>
        private void PlayBoomSfx()
        {
            var stream = GD.Load<AudioStream>("res://gameAsset/audios/sfx/weapon/snowball/snowball_special_missileBoom.ogg");
            if (stream == null)
            {
                return;
            }

            var player = new AudioStreamPlayer3D
            {
                Name = "BoomSfx",
                Bus = "SFX",
                Stream = stream,
                UnitSize = 10f,
                MaxDistance = 60f,
                VolumeDb = 4f,
            };
            GetParent().AddChild(player);
            player.GlobalPosition = GlobalPosition;
            player.Play();
            player.Finished += () => { if (IsInstanceValid(player)) player.QueueFree(); };
        }

        /// <summary>用一个快速膨胀并淡出的球体直观显示球形伤害范围。</summary>
        private void SpawnBlastSphere()
        {
            var parent = GetParent();

            var shader = GD.Load<Shader>("res://gameAsset/shaders/blastSphere.gdshader");
            var material = new ShaderMaterial { Shader = shader };
            material.SetShaderParameter("band_color", new Color(0.78f, 0.93f, 1f));
            material.SetShaderParameter("outline_color", new Color(0.58f, 0.82f, 0.98f));
            material.SetShaderParameter("core_color", Colors.White);
            material.SetShaderParameter("fade", 1f);

            var sphere = new MeshInstance3D
            {
                Name = "BlastRadius",
                Mesh = new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 24, Rings = 12, Material = material },
                Scale = Vector3.One * 0.2f,
            };
            parent.AddChild(sphere);
            sphere.GlobalPosition = GlobalPosition;

            var grow = parent.CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            // 0.20s 铺开到最大，停留 0.10s，再用 0.30s 淡出（干脆不拖沓）
            grow.TweenProperty(sphere, "scale", Vector3.One * ExplosionRadius, 0.20f);
            grow.TweenInterval(0.10f);
            grow.TweenProperty(material, "shader_parameter/fade", 0f, 0.30f)
                .SetEase(Tween.EaseType.InOut);
            grow.TweenCallback(Callable.From(() =>
            {
                if (IsInstanceValid(sphere))
                {
                    sphere.QueueFree();
                }
            }));
        }

        /// <summary>向球形范围四散炸开的粒子。</summary>
        private void SpawnBurstParticles()
        {
            var parent = GetParent();

            var snow = new StandardMaterial3D
            {
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoTexture = GD.Load<Texture2D>("res://gameAsset/textures/ui/icons/icon_snowflake_white.png"),
                AlbedoColor = new Color(0.88f, 0.95f, 1f),
                VertexColorUseAsAlbedo = true,      // 让粒子 Color 生效
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            };

            var burst = new CpuParticles3D
            {
                Name = "BlastBurst",
                OneShot = true,
                Explosiveness = 1f,
                Amount = 64,
                Lifetime = 0.6f,
                LocalCoords = false,
                Direction = Vector3.Up,
                Spread = 180f,
                InitialVelocityMin = 4f,
                InitialVelocityMax = ExplosionRadius * 2.4f,
                Gravity = new Vector3(0f, -4f, 0f),
                ScaleAmountMin = 0.5f,
                ScaleAmountMax = 1.2f,
                Color = new Color(0.88f, 0.95f, 1f),   // 浅白蓝
                Mesh = new QuadMesh { Size = new Vector2(0.2f, 0.2f), Material = snow },
            };
            parent.AddChild(burst);
            burst.GlobalPosition = GlobalPosition;
            burst.Restart();
            burst.Emitting = true;

            var cleanup = parent.CreateTween();
            cleanup.TweenInterval(1.2f);
            cleanup.TweenCallback(Callable.From(() => { if (IsInstanceValid(burst)) burst.QueueFree(); }));
        }

        /// <summary>爆炸特效：爆炸本体放大 + 扩散冲击波环。</summary>
        private void SpawnExplosionVfx()
        {
            var parent = GetParent();

            var explosionScene = GD.Load<PackedScene>("res://scenes/vfx/snowEffect/snowExplosion.tscn");
            if (explosionScene != null)
            {
                var fx = explosionScene.Instantiate<Node3D>();
                parent.AddChild(fx);
                fx.GlobalPosition = GlobalPosition;
                fx.Scale = Vector3.One * 2.4f;

                var grow = parent.CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
                grow.TweenProperty(fx, "scale", Vector3.One * 3.6f, 0.35f);
            }

            var shockScene = GD.Load<PackedScene>("res://scenes/vfx/snowEffect/snowShockwave.tscn");
            if (shockScene != null)
            {
                var shock = shockScene.Instantiate<Node3D>();
                parent.AddChild(shock);
                shock.GlobalPosition = GlobalPosition + new Vector3(0f, 0.25f, 0f);
                shock.Scale = Vector3.One * 0.8f;

                var ring = parent.CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
                ring.TweenProperty(shock, "scale", Vector3.One * 7.0f, 0.4f);
            }

            var impactScene = GD.Load<PackedScene>("res://scenes/vfx/snowEffect/snowImpactStar.tscn");
            if (impactScene != null)
            {
                var impact = impactScene.Instantiate<Node3D>();
                parent.AddChild(impact);
                impact.GlobalPosition = GlobalPosition;
                impact.Scale = Vector3.One * 1.8f;
            }
        }

        /// <summary>导弹销毁后尾迹继续飘散，不会瞬间消失。</summary>
        private void DetachTrail()
        {
            if (GetNodeOrNull<CpuParticles3D>("Trail") is not { } trail)
            {
                return;
            }

            var parent = GetParent();
            trail.Reparent(parent, true);
            trail.Emitting = false;

            var cleanup = parent.CreateTween();
            cleanup.TweenInterval(1.4f);
            cleanup.TweenCallback(Callable.From(() => { if (IsInstanceValid(trail)) trail.QueueFree(); }));
        }
    }
}
