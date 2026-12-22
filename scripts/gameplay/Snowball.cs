using System.Collections.Generic;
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
        /// <summary>必杀技弹体使用：不伤害/不穿透同阵营角色，避免误伤队友。</summary>
        [Export] public bool IgnoreAllies { get; set; }
        /// <summary>雪锥等有尖头的弹体朝速度方向，而不是固定指向世界 +Z。</summary>
        [Export] public bool AlignToVelocity { get; set; }
        /// <summary>可穿透的目标数量；0 表示命中即消失。</summary>
        [Export] public int PierceCount { get; set; }

        private readonly HashSet<Rid> _pierceExclude = new();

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
            AlignToFlightDirection();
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
                Velocity = (AlignToVelocity ? GlobalTransform.Basis.Z : -GlobalTransform.Basis.Z) * Speed;
            }

            // 前段直线飞行：不施加重力，但保留竖直速度（保证沿瞄准方向直线飞）
            if (_travelled >= StraightDistance)
            {
                Velocity += new Vector3(0f, -Gravity * dt, 0f);
            }

            AlignToFlightDirection();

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
                var stone = FindIceCurlStone(collider);
                if (stone != null)
                {
                    stone.ApplyAttackPush(Shooter, Velocity.Normalized(), Mathf.Max(1f, Damage / 10f) * Mathf.Max(1f, Scale.X));
                    Die(false);
                    return;
                }

                var dummy = FindDummy(collider);
                var playerTarget = FindPlayerTarget(collider);
                var headshot = false;

                if (dummy != null)
                {
                    headshot = GlobalPosition.Y - dummy.GlobalPosition.Y >= 1.25f;
                    var damage = Damage * (headshot ? 1.5f : 1f);
                    dummy.TakeDamage(damage);
                    Shooter?.AddPowerFromDamage(damage);
                    if (Shooter != null && IsInstanceValid(Shooter) && Shooter.UltimateDebugSmoke)
                    {
                        GD.Print($"[UltimateSmoke] snowballHit {dummy.Name} damage={damage:0.0} pierceRemaining={PierceCount}");
                    }
                }
                else if (playerTarget != null)
                {
                    headshot = GlobalPosition.Y - playerTarget.GlobalPosition.Y >= 1.25f;
                    var damage = Damage * (headshot ? 1.5f : 1f);
                    playerTarget.TakeDamage(damage, GlobalPosition, 2.5f);
                    Shooter?.AddPowerFromDamage(damage);
                    if (Shooter != null && IsInstanceValid(Shooter) && Shooter.UltimateDebugSmoke)
                    {
                        GD.Print($"[UltimateSmoke] snowballHit {playerTarget.Name} damage={damage:0.0} pierceRemaining={PierceCount}");
                    }
                }

                if ((dummy != null || playerTarget != null) && PierceCount > 0)
                {
                    PierceCount--;
                    AddPierceIgnore(dummy != null ? (Node)dummy : playerTarget);
                    GlobalPosition = next;
                    return;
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

        /// <summary>
        /// AlignToVelocity 时让模型尖端（雪锥模型本地 +Z）朝向当前速度方向。
        /// 重力改变速度后每帧重新对齐，使尖头始终指向飞行方向而不是固定世界方向。
        /// </summary>
        private void AlignToFlightDirection()
        {
            if (!AlignToVelocity || Velocity.LengthSquared() < 0.0001f)
            {
                return;
            }

            var forward = Velocity.Normalized();
            var up = Mathf.Abs(forward.Dot(Vector3.Up)) > 0.98f ? Vector3.Forward : Vector3.Up;
            var right = up.Cross(forward);
            if (right.LengthSquared() < 0.0001f)
            {
                right = Vector3.Right;
            }

            right = right.Normalized();
            var modelUp = forward.Cross(right).Normalized();
            var currentScale = GlobalBasis.Scale;
            GlobalBasis = new Basis(right, modelUp, forward).Scaled(currentScale);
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
                if (node is PlayerController pc && pc != Shooter && !pc.IsDead && !pc.IsInvulnerable &&
                    !IsAlly(pc))
                {
                    return pc;
                }

                node = node.GetParent();
            }

            return null;
        }

        private static UltimateIceCurlStone? FindIceCurlStone(Node node)
        {
            while (node != null)
            {
                if (node is UltimateIceCurlStone stone)
                {
                    return stone;
                }

                node = node.GetParent();
            }

            return null;
        }

        /// <summary>穿透后把已命中目标及其受击盒加入后续射线排除列表。</summary>
        private void AddPierceIgnore(Node? target)
        {
            if (target == null)
            {
                return;
            }

            if (target is CollisionObject3D body)
            {
                _pierceExclude.Add(body.GetRid());
            }

            foreach (var child in target.GetChildren())
            {
                if (child is CollisionObject3D collision)
                {
                    _pierceExclude.Add(collision.GetRid());
                }

                foreach (var grandChild in child.GetChildren())
                {
                    if (grandChild is CollisionObject3D nested)
                    {
                        _pierceExclude.Add(nested.GetRid());
                    }
                }
            }
        }

        /// <summary>收集翻滚/倒地起身保护中的角色刚体与受击盒 RID，让雪球直接穿过。</summary>
        private Godot.Collections.Array<Rid> BuildInvulnerableExclude()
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

                    var isAlly = IsAlly(pc);
                    if (!pc.IsInvulnerable && !isAlly && !_pierceExclude.Contains(pc.GetRid()))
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

            foreach (var rid in _pierceExclude)
            {
                exclude.Add(rid);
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
