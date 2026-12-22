using Godot;
using System.Collections.Generic;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>雪剑蓄力剑气：月牙网格 + 手动发射的 GPU 粒子，避免发射器原点漏粒子。</summary>
    public partial class SnowSwordWave : Node3D, IBotDodgeThreat
    {
        [Export] public float Speed { get; set; } = 11f;
        [Export] public float Lifetime { get; set; } = 0.75f;
        [Export] public float Damage { get; set; } = 32f;
        [Export] public float VisualScale { get; set; } = 1.9f;
        [Export] public float ParticleWind { get; set; } = 0.28f;
        [Export] public float ParticleInherit { get; set; } = 0.3f;

        private const float ArcDegrees = 112f;
        private const float RInner = 0.78f;
        private const float ROuter = 1.55f;
        private const float Curl = 0.48f;

        private float _age;
        private bool _released;
        private Vector3 _lastPosition;
        private MeshInstance3D _mesh;
        private ShaderMaterial _material;
        private readonly HashSet<TrainingDummy> _hit = new();
        private readonly HashSet<PlayerController> _hitPlayers = new();
        private readonly HashSet<ulong> _hitStones = new();
        public PlayerController Shooter { get; set; }
        public Vector3 CurrentVelocity => _released ? Vector3.Zero : GlobalTransform.Basis.Z * Speed;

        public bool IsThreatActive => !_released && !IsQueuedForDeletion();
        public bool RequiresMovementToAvoid => false;
        public Vector3 ThreatPosition => GlobalPosition + Vector3.Up * 1.0f;
        public Vector3 ThreatVelocity => CurrentVelocity;
        public Vector3 ThreatAcceleration => Vector3.Zero;
        public float ThreatRadius => 2.4f;
        public float ThreatHorizon => 0.8f;
        private readonly List<(GpuParticles3D node, ParticleProcessMaterial material, float rate, float lifetime)> _emitters = new();

        public override void _Ready()
        {
            AddToGroup("projectile");
            BuildMesh();
            CreateEmitters();
            Scale = Vector3.One * VisualScale;
            _lastPosition = GlobalPosition;
        }

        // ---------------------------------------------------------------- 月牙

        private void BuildMesh()
        {
            const int Seg = 40;
            var arc = Mathf.DegToRad(ArcDegrees);

            var vertices = new Vector3[(Seg + 1) * 2];
            var uvs = new Vector2[vertices.Length];
            var indices = new int[Seg * 6];

            for (var i = 0; i <= Seg; i++)
            {
                var t = i / (float)Seg;
                var angle = -arc * 0.5f + arc * t;
                var dir = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));

                var taper = Mathf.Pow(Mathf.Sin(t * Mathf.Pi), 0.5f);
                var inner = ROuter - (ROuter - RInner) * taper;
                var curl = new Vector3(0f, 0f, Curl * taper);

                vertices[i * 2] = dir * inner + curl;
                vertices[i * 2 + 1] = dir * ROuter;
                uvs[i * 2] = new Vector2(t, 0f);
                uvs[i * 2 + 1] = new Vector2(t, 1f);
            }

            for (var i = 0; i < Seg; i++)
            {
                var v = i * 2;
                indices[i * 6] = v; indices[i * 6 + 1] = v + 2; indices[i * 6 + 2] = v + 1;
                indices[i * 6 + 3] = v + 1; indices[i * 6 + 4] = v + 2; indices[i * 6 + 5] = v + 3;
            }

            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = vertices;
            arrays[(int)Mesh.ArrayType.TexUV] = uvs;
            arrays[(int)Mesh.ArrayType.Index] = indices;

            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

            _material = new ShaderMaterial
            {
                Shader = GD.Load<Shader>("res://gameAsset/shaders/swordWave.gdshader"),
            };
            _material.SetShaderParameter("slash_tex", GD.Load<Texture2D>("res://gameAsset/textures/vfx/swordSlash/slashBlade.png"));
            _material.SetShaderParameter("fade", 1f);
            _material.SetShaderParameter("erode", 0f);

            _mesh = new MeshInstance3D
            {
                Name = "Wave",
                Mesh = mesh,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = _material,
            };

            AddChild(_mesh);
        }


        // ---------------------------------------------------------------- 粒子

        private void CreateEmitters()
        {
            var defs = new (string path, float size, float scaleMin, float scaleMax, float lifetime, string name)[]
            {
                ("res://gameAsset/textures/vfx/particles/snowFlakeSoft.png", 0.34f, 0.30f, 0.95f, 0.55f, "TrailSnow"),
                ("res://gameAsset/textures/vfx/particles/sparkStar.png",     0.36f, 0.30f, 0.90f, 0.42f, "TrailStar"),
                ("res://gameAsset/textures/vfx/particles/softDot.png",       0.30f, 0.25f, 0.75f, 0.50f, "TrailDot"),
            };

            foreach (var def in defs)
            {
                var tex = GD.Load<Texture2D>(def.path);
                if (tex == null)
                {
                    continue;
                }

                var material = new ShaderMaterial
                {
                    Shader = GD.Load<Shader>("res://gameAsset/shaders/snowParticleBillboard.gdshader"),
                };
                material.SetShaderParameter("albedo_tex", tex);
                material.SetShaderParameter("tint", new Color(1.0f, 1.04f, 1.12f));
                material.SetShaderParameter("glow", 3.0f);

                var process = new ParticleProcessMaterial
                {
                    EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
                    EmissionBoxExtents = new Vector3(1.22f, 0.20f, 0.26f),   // 覆盖月牙的弧宽
                    Direction = Vector3.Up,
                    Spread = 180f,
                    InitialVelocityMin = 0.05f,
                    InitialVelocityMax = 0.5f,
                    Gravity = new Vector3(0f, -0.2f, 0f),
                    ScaleMin = def.scaleMin,
                    ScaleMax = def.scaleMax,
                    Color = Colors.White,

                    // 随机初始角度与自转
                    AngleMin = -180f,
                    AngleMax = 180f,
                    AngularVelocityMin = -90f,
                    AngularVelocityMax = 90f,

                    // 湍流：模拟雪花受风影响的不规则飘动
                    TurbulenceEnabled = true,
                    TurbulenceNoiseStrength = 1.6f,
                    TurbulenceNoiseScale = 4.0f,
                    TurbulenceNoiseSpeed = new Vector3(1.2f, 0.8f, 1.2f),
                    TurbulenceNoiseSpeedRandom = 0.8f,
                    TurbulenceInfluenceMin = 0.12f,
                    TurbulenceInfluenceMax = 0.45f,
                };

                var shrinkCurve = new Curve();
                shrinkCurve.AddPoint(new Vector2(0f, 1f));
                shrinkCurve.AddPoint(new Vector2(0.25f, 0.72f));
                shrinkCurve.AddPoint(new Vector2(0.6f, 0.3f));
                shrinkCurve.AddPoint(new Vector2(1f, 0.03f));
                process.ScaleCurve = new CurveTexture { Curve = shrinkCurve };

                var ramp = new Gradient();
                ramp.Colors = new[]
                {
                    new Color(1f, 1f, 1f, 0.95f),
                    new Color(1f, 1f, 1f, 0.55f),
                    new Color(1f, 1f, 1f, 0f),
                };
                ramp.Offsets = new[] { 0f, 0.5f, 1f };
                process.ColorRamp = new GradientTexture1D { Gradient = ramp };

                var node = new GpuParticles3D
                {
                    Name = def.name,
                    Amount = 38,
                    Lifetime = def.lifetime,
                    Emitting = true,
                    LocalCoords = false,
                    ProcessMaterial = process,
                    DrawPass1 = new QuadMesh { Size = new Vector2(def.size, def.size), Material = material },
                    VisibilityAabb = new Aabb(new Vector3(-12f, -8f, -24f), new Vector3(24f, 16f, 48f)),
                };

                var parent = GetParent() ?? this;
                parent.AddChild(node);
                // 前移到月牙中段半径（1.16 × 1.9 ≈ 2.2m），让粒子与光带重合
                node.GlobalPosition = GlobalPosition + GlobalTransform.Basis.Z * 1.16f;

                _emitters.Add((node, process, 24f, def.lifetime));
            }
        }


        // ---------------------------------------------------------------- 生命周期

        public override void _PhysicsProcess(double delta)
        {
            var dt = (float)delta;
            _age += dt;

            if (_released)
            {
                return;
            }

            var forward = GlobalTransform.Basis.Z;
            GlobalPosition += forward * Speed * dt;
            GlobalPosition += Vector3.Up * Mathf.Sin(_age * 12f) * 0.004f;

            FollowEmitters();
            CheckHit();

            var k = Mathf.Clamp(_age / Lifetime, 0f, 1f);
            _material.SetShaderParameter("fade", 1f - k * k);

            var erode = Mathf.Clamp((_age - Lifetime * 0.55f) / (Lifetime * 0.45f), 0f, 1f);
            _material.SetShaderParameter("erode", erode);

            Scale = Vector3.One * VisualScale * Mathf.Lerp(1f, 1.12f, k);

            if (_age >= Lifetime)
            {
                ReleaseTrailAndFree();
            }
        }

        private async void ReleaseTrailAndFree()
        {
            if (_released)
            {
                return;
            }

            _released = true;

            // 剑气消失：立即停止所有发射器，只让已有粒子自然消散
            foreach (var entry in _emitters)
            {
                if (entry.node != null && IsInstanceValid(entry.node))
                {
                    entry.node.Emitting = false;
                }
            }

            await ToSignal(GetTree().CreateTimer(0.85f), SceneTreeTimer.SignalName.Timeout);

            foreach (var entry in _emitters)
            {
                if (entry.node != null && IsInstanceValid(entry.node))
                {
                    entry.node.QueueFree();
                }
            }

            _emitters.Clear();
            QueueFree();
        }

        /// <summary>三个矩形发射器跟随剑气的位置/朝向/缩放。</summary>
        private void FollowEmitters()
        {
            if (_emitters.Count == 0)
            {
                return;
            }

            var s = GlobalTransform.Basis.Scale.X;
            var basis = new Basis(Vector3.Up, GlobalRotation.Y).Scaled(new Vector3(s, s, s));

            // 继承剑气速度 + 反向风
            var forward = GlobalTransform.Basis.Z;
            var dir = new Vector3(forward.X, 0f, forward.Z).Normalized();
            var force = dir * (Speed * ParticleInherit) - dir * ParticleWind + new Vector3(0f, -0.15f, 0f);

            foreach (var entry in _emitters)
            {
                if (entry.node != null && IsInstanceValid(entry.node))
                {
                    entry.node.GlobalTransform = new Transform3D(
                        basis,
                        GlobalPosition + GlobalTransform.Basis.Z * 1.16f);
                    entry.material.Gravity = force;
                }
            }
        }

        private void CheckHit()
        {
            var yaw = GlobalRotation.Y;
            var basis = new Basis(Vector3.Up, yaw);

            // 用盒形区域扫过剑气当前位置：覆盖整道弯月的宽度，避免只命中中线
            var shape = new BoxShape3D { Size = new Vector3(4.2f, 1.8f, 1.4f) };
            var query = new PhysicsShapeQueryParameters3D
            {
                Shape = shape,
                Transform = new Transform3D(basis, GlobalPosition + Vector3.Up * 1.0f),
                CollideWithAreas = true,
            };

            var results = GetWorld3D().DirectSpaceState.IntersectShape(query, 16);
            foreach (var result in results)
            {
                if (result["collider"].As<GodotObject>() is UltimateIceCurlStone stone)
                {
                    if (_hitStones.Add(stone.GetInstanceId()))
                    {
                        stone.ApplyAttackPush(Shooter, GlobalTransform.Basis.Z, 1.4f);
                    }

                    continue;
                }

                if (result["collider"].As<GodotObject>() is not Hitbox box)
                {
                    continue;
                }

                // 翻滚 / 倒地起身无敌中的角色可以躲开剑气
                if (box.Owner3D is PlayerController invulnerableTarget && invulnerableTarget.IsInvulnerable)
                {
                    continue;
                }

                if (box.Owner3D is TrainingDummy dummy && _hit.Add(dummy))
                {
                    var damage = Damage * box.DamageMultiplier;
                    dummy.TakeDamage(damage);
                    Shooter?.AddPowerFromDamage(damage);
                }
                else if (box.Owner3D is PlayerController pc && pc != Shooter && !pc.IsDead && !pc.IsInvulnerable && _hitPlayers.Add(pc))
                {
                    // 剑气只由满蓄力雪剑产生；保留击飞状态，但击飞力度远小于近战直接命中
                    var damage = Damage * box.DamageMultiplier;
                    pc.TakeDamage(damage, GlobalPosition, 2f, true, 2.6f);
                    Shooter?.AddPowerFromDamage(damage);
                }
            }
        }
    }
}
