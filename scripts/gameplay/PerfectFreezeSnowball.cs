using Godot;
using System.Collections.Generic;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 完美冻结雪球：发射阶段不受重力，沿当前速度方向按速度大小逐渐拉长（视觉与碰撞体同步呈椭球），
    /// 内部为白色、3D 描边为子弹原色；冻结后静止，内部白色、描边变为灰色，椭球化解除；
    /// 释放后从静止沿随机方向逐渐加速飞行并保持白色（不受重力）；命中角色、障碍物或地面后消失，不反弹。
    /// </summary>
    public partial class PerfectFreezeSnowball : Node3D, IBotDodgeThreat
    {
        [Export] public float Damage { get; set; } = 6f;
        [Export] public float ReleaseLifetime { get; set; } = 6f;

        public PlayerController Shooter { get; set; }
        /// <summary>为 true 时只命中敌方玩家；完美冻结默认不启用，冷冻光束的拖尾雪球启用。</summary>
        public bool IgnoreAllies { get; set; }
        public Vector3 Velocity { get; set; }
        public Vector3 CurrentVelocity => Velocity;
        public bool IsFrozen => _phase == Phase.Frozen;
        public bool IsActive => _phase != Phase.Gone;

        public bool IsThreatActive => IsActive && !IsFrozen;
        public bool RequiresMovementToAvoid => false;
        public Vector3 ThreatPosition => GlobalPosition;
        public Vector3 ThreatVelocity => CurrentVelocity;
        public Vector3 ThreatAcceleration => _phase == Phase.Released ? _releaseDirection * _releaseAcceleration : Vector3.Zero;
        public float ThreatRadius => 0.65f * Mathf.Max(Scale.X, Mathf.Max(Scale.Y, Scale.Z));
        public float ThreatHorizon => 0.85f;

        private enum Phase
        {
            Flying,
            Frozen,
            Released,
            Gone,
        }

        private static readonly string[] PlayerGroups = { "player", "trainingDummy" };
        private static readonly Dictionary<ulong, ExcludeCache> ExcludeCaches = new();
        private static readonly Dictionary<Color, StandardMaterial3D> TintedMaterials = new();
        private static readonly Dictionary<ulong, Mesh> OutlineMeshCache = new();
        private static readonly Dictionary<int, ConvexPolygonShape3D> EllipsoidShapeCache = new();
        private static readonly Dictionary<Color, ShaderMaterial> OutlineMaterials = new();
        private static readonly Color FrozenOutlineColor = new Color(0.46f, 0.49f, 0.53f, 1f);
        private const float HitColliderRadius = 0.18f;
        private const float FlightStretchPerSpeed = 0.055f;
        private const float FlightStretchRampTime = 0.3f;

        private sealed class ExcludeCache
        {
            public long Frame = -1;
            public readonly Godot.Collections.Array<Rid> Exclude = new();
        }

        private Phase _phase = Phase.Flying;
        private float _totalAge;
        private readonly HashSet<ulong> _flyingHitTargets = new();
        private float _releaseAge;
        private float _flightStretchElapsed = FlightStretchRampTime;
        private float _flightTargetStretch = 1f;
        private Vector3 _releaseDirection = Vector3.Up;
        private float _releaseAcceleration;
        private float _maxReleaseSpeed;
        private MeshInstance3D _mesh;
        private OmniLight3D _light;
        private Area3D _hitArea;
        private CollisionShape3D _hitShape;
        private Node3D _model;
        private MeshInstance3D _outlineShell;
        private Transform3D _modelRestTransform;
        private Transform3D _hitAreaRestTransform;
        private bool _outlineIsFrozen;
        private Color _color = Colors.White;
        private PhysicsRayQueryParameters3D _query;

        public override void _Ready()
        {
            AddToGroup("projectile");
            AddToGroup("perfectFreezeSnowball");
            _mesh = FindFirstMesh(this);
            _light = GetNodeOrNull<OmniLight3D>("GlowLight");
            _hitArea = GetNodeOrNull<Area3D>("HitArea");
            _hitShape = GetNodeOrNull<CollisionShape3D>("HitArea/HitShape");
            _model = GetNodeOrNull<Node3D>("Model");
            if (_model != null)
            {
                _modelRestTransform = _model.Transform;
            }

            if (_hitArea != null)
            {
                _hitAreaRestTransform = _hitArea.Transform;
            }

            if (_hitShape != null)
            {
                _hitShape.Shape = GetEllipsoidShape(1f);
            }

            EnsureOutlineShell();
        }

        /// <summary>生成反向外壳描边：复用雪球主体网格，按法线外扩并用背面描边着色器绘制。</summary>
        private void EnsureOutlineShell()
        {
            if (_mesh?.Mesh == null || _mesh.Mesh.GetSurfaceCount() == 0)
            {
                return;
            }

            var sourceMesh = _mesh.Mesh;
            var meshKey = sourceMesh.GetInstanceId();
            if (!OutlineMeshCache.TryGetValue(meshKey, out var outlineMesh))
            {
                // 只取雪球主体表面（M_Snow），不把原有的深色线条表面当作外壳。
                var arrays = sourceMesh.SurfaceGetArrays(0);
                var shellMesh = new ArrayMesh();
                shellMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
                outlineMesh = shellMesh;
                OutlineMeshCache[meshKey] = outlineMesh;
            }

            var outlineMaterial = GetOutlineMaterial(Colors.White);
            if (outlineMaterial == null)
            {
                return;
            }

            var shell = new MeshInstance3D
            {
                Name = "OutlineShell",
                Mesh = outlineMesh,
                MaterialOverride = outlineMaterial,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            _mesh.AddChild(shell);
            _outlineShell = shell;
        }

        private static ShaderMaterial GetOutlineMaterial(Color color)
        {
            if (OutlineMaterials.TryGetValue(color, out var cached))
            {
                return cached;
            }

            var shader = GD.Load<Shader>("res://gameAsset/shaders/snowballToonOutline.gdshader");
            if (shader == null)
            {
                return null;
            }

            var material = new ShaderMaterial { Shader = shader };
            material.SetShaderParameter("outline_color", color);
            material.SetShaderParameter("outline_pixels", 3.5f);
            material.SetShaderParameter("max_pixels", 8.0f);
            OutlineMaterials[color] = material;
            return material;
        }

        public void Setup(Color color, float scale, float damage)
        {
            Scale = Vector3.One * scale;
            Damage = damage;
            _color = color;
            _outlineIsFrozen = false;
            Tint(Colors.White);              // 内部恒为白色
            SetLightColor(color);
            SetOutlineColor(color);          // 发射阶段的描边使用子弹原色

            if (_light != null)
            {
                var lightScale = Mathf.Clamp(scale, 0.8f, 1.25f);
                _light.LightEnergy = 0.8f * lightScale;
                _light.OmniRange = 2.2f * lightScale;
            }
        }

        public void Launch(Vector3 velocity)
        {
            _phase = Phase.Flying;
            Velocity = velocity;
            _totalAge = 0f;
            _flyingHitTargets.Clear();
            _flightStretchElapsed = 0f;
            _flightTargetStretch = 1f + velocity.Length() * FlightStretchPerSpeed;
            // 发射瞬间先保持球形，随后在飞行中逐渐沿速度方向拉长。
            ApplyFlightShape(velocity, 1f);
            SetPhysicsProcess(true);
        }

        public void Freeze()
        {
            if (_phase == Phase.Gone)
            {
                return;
            }

            _phase = Phase.Frozen;
            Velocity = Vector3.Zero;
            ResetFlightShape();
            if (_hitArea != null)
            {
                _hitArea.Monitoring = false;
            }

            _color = Colors.White;       // 冻结后特效/灯光使用白色
            _outlineIsFrozen = true;
            Tint(Colors.White);
            SetLightColor(Colors.White);
            SetOutlineColor(FrozenOutlineColor);
            SetPhysicsProcess(false);   // 冻结期间跳过整颗雪球的物理回调
        }

        public void Release(Vector3 direction, float acceleration, float maxSpeed)
        {
            if (_phase == Phase.Gone)
            {
                return;
            }

            _phase = Phase.Released;
            Velocity = Vector3.Zero;    // 释放瞬间速度为 0，再逐渐加速
            _releaseDirection = direction.LengthSquared() > 0.0001f ? direction.Normalized() : Vector3.Up;
            _releaseAcceleration = Mathf.Max(0f, acceleration);
            _maxReleaseSpeed = Mathf.Max(0f, maxSpeed);
            ResetFlightShape();
            if (_hitArea != null)
            {
                _hitArea.Monitoring = true;
            }

            Tint(Colors.White);
            SetLightColor(_color);
            SetOutlineColor(_outlineIsFrozen ? FrozenOutlineColor : _color);
            _releaseAge = 0f;
            SetPhysicsProcess(true);
        }

        public override void _PhysicsProcess(double delta)
        {
            if (_phase == Phase.Gone || _phase == Phase.Frozen)
            {
                return;
            }

            var dt = (float)delta;
            _totalAge += dt;
            if (_totalAge > 14f)
            {
                Destroy();
                return;
            }

            if (_phase == Phase.Flying && _flightStretchElapsed < FlightStretchRampTime)
            {
                _flightStretchElapsed = Mathf.Min(_flightStretchElapsed + dt, FlightStretchRampTime);
                var u = _flightStretchElapsed / FlightStretchRampTime;
                var eased = 1f - (1f - u) * (1f - u);   // 渐入拉长
                var stretch = Mathf.Lerp(1f, _flightTargetStretch, eased);
                ApplyFlightShape(Velocity, stretch);
            }

            if (_phase == Phase.Released)
            {
                _releaseAge += dt;
                if (_releaseAge >= ReleaseLifetime)
                {
                    Destroy();
                    return;
                }

                // 不受重力影响：速度从 0 开始沿随机方向持续加速，直到达到该雪球的速度上限。
                if (_releaseAcceleration > 0f)
                {
                    Velocity += _releaseDirection * _releaseAcceleration * dt;
                    if (_maxReleaseSpeed > 0f)
                    {
                        var speed = Velocity.Length();
                        if (speed > _maxReleaseSpeed)
                        {
                            Velocity = Velocity / speed * _maxReleaseSpeed;
                        }
                    }
                }
            }

            var next = GlobalPosition + Velocity * dt;
            _query ??= PhysicsRayQueryParameters3D.Create(Vector3.Zero, Vector3.Zero);
            _query.From = GlobalPosition;
            _query.To = next;
            _query.CollideWithAreas = true;
            _query.Exclude = GetSharedExclude();
            var hit = GetWorld3D().DirectSpaceState.IntersectRay(_query);

            if (hit.Count > 0 && !IsIgnoredAllyHit(hit["collider"].As<GodotObject>() as Node))
            {
                var hitPosition = (Vector3)hit["position"];
                var collider = hit["collider"].As<GodotObject>() as Node;

                var pierced = _phase == Phase.Flying;
                if (TryHitCharacter(collider, pierced, out var newHit))
                {
                    if (pierced)
                    {
                        if (newHit)
                        {
                            SpawnHitEffect(hitPosition);
                        }

                        // 一阶段雪球可以穿过角色继续飞行。
                    }
                    else
                    {
                        GlobalPosition = hitPosition;
                        Destroy();
                        return;
                    }
                }
                else
                {
                    // 与普通雪球一致：撞到障碍物或地面也是命中，直接消失而不是反弹。
                    GlobalPosition = hitPosition;
                    Destroy();
                    return;
                }
            }

            GlobalPosition = next;

            // 射线只做线段检测；如果由于碰撞层原因漏掉地面，仍在这里兜底命中消失。
            if (GlobalPosition.Y <= 0.15f)
            {
                GlobalPosition = new Vector3(GlobalPosition.X, 0.15f, GlobalPosition.Z);
                Destroy();
                return;
            }

            // 椭球碰撞体（飞行阶段）/球形碰撞体（解冻后）也参与角色与场景命中。
            if (TryHitArea())
            {
                Destroy();
            }
        }

        /// <summary>按当前速度方向与渐变拉伸量，更新模型和碰撞体的椭球形状；速度为 0 时恢复原形。</summary>
        private void ApplyFlightShape(Vector3 velocity, float stretch)
        {
            var speed = velocity.Length();
            if (speed <= 0.001f)
            {
                ResetFlightShape();
                return;
            }

            var direction = velocity / speed;
            var rotation = new Basis(new Quaternion(Vector3.Up, direction));

            if (_model != null)
            {
                // 注意乘法顺序：先转向速度方向，再在模型自身坐标轴上沿 Y 拉伸。
                // Basis.Scaled() 缩放的是基矩阵行（父空间轴），直接叠加在旋转后会导致所有子弹沿世界 Y 轴拉伸。
                var basis = _modelRestTransform.Basis * rotation * Basis.Identity.Scaled(new Vector3(1f, stretch, 1f));
                _model.Transform = new Transform3D(basis, _modelRestTransform.Origin);
            }

            if (_hitArea != null)
            {
                var basis = _hitAreaRestTransform.Basis * rotation;
                _hitArea.Transform = new Transform3D(basis, _hitAreaRestTransform.Origin);
            }

            if (_hitShape != null)
            {
                _hitShape.Shape = GetEllipsoidShape(stretch);
            }
        }

        private void ResetFlightShape()
        {
            _flightStretchElapsed = FlightStretchRampTime;
            _flightTargetStretch = 1f;
            if (_model != null)
            {
                _model.Transform = _modelRestTransform;
            }

            if (_hitArea != null)
            {
                _hitArea.Transform = _hitAreaRestTransform;
            }

            if (_hitShape != null)
            {
                _hitShape.Shape = GetEllipsoidShape(1f);
            }
        }

        private static ConvexPolygonShape3D GetEllipsoidShape(float stretch)
        {
            var quantized = Mathf.Max(1f, Mathf.Round(stretch * 20f) / 20f);
            var key = Mathf.RoundToInt(quantized * 100f);
            if (EllipsoidShapeCache.TryGetValue(key, out var cached))
            {
                return cached;
            }

            // 局部 Y 轴为速度方向；按速度比例拉长成旋转椭球。
            const int Rings = 6;
            const int Segments = 10;
            var points = new List<Vector3>
            {
                new(0f, HitColliderRadius * quantized, 0f),
                new(0f, -HitColliderRadius * quantized, 0f),
            };

            for (var ring = 1; ring < Rings; ring++)
            {
                var latitude = Mathf.Lerp(-Mathf.Pi * 0.5f, Mathf.Pi * 0.5f, ring / (float)Rings);
                var y = HitColliderRadius * quantized * Mathf.Sin(latitude);
                var ringRadius = HitColliderRadius * Mathf.Cos(latitude);
                for (var segment = 0; segment < Segments; segment++)
                {
                    var longitude = segment * Mathf.Tau / Segments;
                    points.Add(new Vector3(ringRadius * Mathf.Cos(longitude), y, ringRadius * Mathf.Sin(longitude)));
                }
            }

            var shape = new ConvexPolygonShape3D { Points = points.ToArray() };
            EllipsoidShapeCache[key] = shape;
            return shape;
        }

        private bool TryHitArea()
        {
            if (_hitArea == null)
            {
                return false;
            }

            var pierced = _phase == Phase.Flying;
            foreach (var area in _hitArea.GetOverlappingAreas())
            {
                if (area is Hitbox box && TryHitCharacter(box, pierced, out var newHit))
                {
                    if (pierced)
                    {
                        if (newHit)
                        {
                            SpawnHitEffect();
                        }

                        // 一阶段雪球穿过角色受击盒继续飞行，障碍物与地面仍会使其消失。
                        continue;
                    }

                    return true;
                }
            }

            foreach (var body in _hitArea.GetOverlappingBodies())
            {
                if (body is Node node && !IsCharacterNode(node))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsCharacterNode(Node node)
        {
            while (node != null)
            {
                if (node is PlayerController || node is TrainingDummy)
                {
                    return true;
                }

                node = node.GetParent();
            }

            return false;
        }

        private bool TryHitCharacter(Node collider, bool pierce, out bool newHit)
        {
            newHit = false;
            var dummy = FindDummy(collider);
            if (dummy != null)
            {
                var targetId = dummy.GetInstanceId();
                if (pierce && _flyingHitTargets.Contains(targetId))
                {
                    return true;
                }

                var headshot = GlobalPosition.Y - dummy.GlobalPosition.Y >= 1.25f;
                var damage = Damage * (headshot ? 1.5f : 1f);
                dummy.TakeDamage(damage);
                if (Shooter != null && IsInstanceValid(Shooter))
                {
                    Shooter.AddPowerFromDamage(damage);
                }

                if (pierce)
                {
                    _flyingHitTargets.Add(targetId);
                }

                newHit = true;
                return true;
            }

            var target = FindPlayerTarget(collider);
            if (target == null)
            {
                return false;
            }

            var playerTargetId = target.GetInstanceId();
            if (pierce && _flyingHitTargets.Contains(playerTargetId))
            {
                return true;
            }

            var playerHeadshot = GlobalPosition.Y - target.GlobalPosition.Y >= 1.25f;
            var playerDamage = Damage * (playerHeadshot ? 1.5f : 1f);
            target.TakeDamage(playerDamage, GlobalPosition, 2.5f);
            if (Shooter != null && IsInstanceValid(Shooter))
            {
                Shooter.AddPowerFromDamage(playerDamage);
            }

            if (pierce)
            {
                _flyingHitTargets.Add(playerTargetId);
            }

            newHit = true;
            return true;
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
                    if (IgnoreAllies && Shooter != null && IsInstanceValid(Shooter)
                        && !Shooter.IsHostileTo(pc))
                    {
                        node = node.GetParent();
                        continue;
                    }

                    return pc;
                }

                node = node.GetParent();
            }

            return null;
        }

        /// <summary>IgnoreAllies 开启时，友军碰撞既不造成伤害，也不能把雪球当作障碍消掉。</summary>
        private bool IsIgnoredAllyHit(Node node)
        {
            if (!IgnoreAllies || Shooter == null || !IsInstanceValid(Shooter))
            {
                return false;
            }

            while (node != null)
            {
                if (node is PlayerController pc)
                {
                    return pc != Shooter && !Shooter.IsHostileTo(pc);
                }

                node = node.GetParent();
            }

            return false;
        }

        /// <summary>
        /// 同一帧内所有完美冻结雪球共享一份排除列表，避免每颗雪球每帧都扫描场景组、创建数组。
        /// 列表按施法者实例 ID 区分，支持多个角色同时施法。
        /// </summary>
        private Godot.Collections.Array<Rid> GetSharedExclude()
        {
            var shooterId = Shooter != null && IsInstanceValid(Shooter) ? Shooter.GetInstanceId() : 0UL;
            if (!ExcludeCaches.TryGetValue(shooterId, out var cache))
            {
                cache = new ExcludeCache();
                ExcludeCaches[shooterId] = cache;
            }

            var frame = (long)Engine.GetPhysicsFrames();
            if (cache.Frame == frame)
            {
                return cache.Exclude;
            }

            cache.Exclude.Clear();
            if (Shooter != null && IsInstanceValid(Shooter))
            {
                AddPlayerRids(Shooter, cache.Exclude);
            }

            var tree = GetTree();
            foreach (var group in PlayerGroups)
            {
                foreach (var node in tree.GetNodesInGroup(group))
                {
                    if (node is PlayerController pc && pc != Shooter && pc.IsInvulnerable)
                    {
                        AddPlayerRids(pc, cache.Exclude);
                    }
                }
            }

            cache.Frame = frame;
            return cache.Exclude;
        }

        private static void AddPlayerRids(PlayerController player, Godot.Collections.Array<Rid> exclude)
        {
            exclude.Add(player.GetRid());
            foreach (var child in player.GetChildren())
            {
                if (child is Hitbox hitbox)
                {
                    exclude.Add(hitbox.GetRid());
                }
            }
        }

        private static MeshInstance3D FindFirstMesh(Node root)
        {
            foreach (var child in root.GetChildren())
            {
                if (child is MeshInstance3D mesh && mesh.Mesh != null)
                {
                    return mesh;
                }

                var nested = FindFirstMesh(child);
                if (nested != null)
                {
                    return nested;
                }
            }

            return null;
        }

        private void SetLightColor(Color color)
        {
            if (_light != null)
            {
                _light.LightColor = color;
            }
        }

        private void SetOutlineColor(Color color)
        {
            if (_outlineShell != null)
            {
                _outlineShell.MaterialOverride = GetOutlineMaterial(color);
            }
        }

        private void Tint(Color color)
        {
            if (_mesh == null)
            {
                return;
            }

            // 颜色只来自 8 色调色板，共用材质而不为每颗雪球单独复制一份。
            if (TintedMaterials.TryGetValue(color, out var cached))
            {
                for (var i = 0; i < _mesh.Mesh.GetSurfaceCount(); i++)
                {
                    _mesh.SetSurfaceOverrideMaterial(i, cached);
                }

                return;
            }

            if (_mesh.GetActiveMaterial(0) is not StandardMaterial3D source)
            {
                return;
            }

            var material = (StandardMaterial3D)source.Duplicate();
            material.AlbedoColor = color;
            material.EmissionEnabled = true;
            material.Emission = color;
            material.EmissionEnergyMultiplier = 1.15f;
            TintedMaterials[color] = material;
            for (var i = 0; i < _mesh.Mesh.GetSurfaceCount(); i++)
            {
                _mesh.SetSurfaceOverrideMaterial(i, material);
            }
        }

        /// <summary>播放与雪球颜色一致的命中/消失特效。</summary>
        private void SpawnHitEffect(Vector3? position = null)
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
            if (fx.GetNodeOrNull<SnowEffectTint>("Tint") is { } tint)
            {
                tint.Gold = false;
                tint.TintColor = _color;
            }

            var parent = GetParent();
            if (parent == null)
            {
                fx.QueueFree();
                return;
            }

            parent.AddChild(fx);
            fx.GlobalPosition = position ?? GlobalPosition;
        }

        public void Destroy(bool instant = false)
        {
            if (_phase == Phase.Gone)
            {
                return;
            }

            _phase = Phase.Gone;
            Velocity = Vector3.Zero;
            SetPhysicsProcess(false);
            if (_light != null)
            {
                _light.Visible = false;
            }

            if (_hitArea != null)
            {
                _hitArea.Monitoring = false;
            }

            if (!instant)
            {
                SpawnHitEffect();
            }

            if (instant)
            {
                QueueFree();
                return;
            }

            var tween = CreateTween().SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);
            tween.TweenProperty(this, "scale", Vector3.One * 0.01f, 0.12f);
            tween.TweenCallback(Callable.From(QueueFree));
        }
    }
}
