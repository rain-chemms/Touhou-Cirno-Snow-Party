using System;
using System.Collections.Generic;
using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 冰壶必杀技的物理冰壶：由玩家推出，受攻击可再次获得冲量。
    /// 冰壶之间和环境由 RigidBody3D 碰撞；对玩家的伤害/击飞由速度扫描结算。
    /// </summary>
    public partial class UltimateIceCurlStone : RigidBody3D
    {
        private const float BaseRadius = 0.46f;
        private const float BaseHeight = 0.71f;
        private const float ModelScale = 3.0f;
        // 冰壶低于该速度时视为已停下，可以被角色带起。
        private const float PickupMaxSpeed = 1.1f;
        private const float PickupDelay = 0.25f;
        private const float PickupRadiusMargin = 0.62f;
        private const float PickupCooldown = 0.65f;

        public PlayerController? Caster { get; set; }
        /// <summary>当前携带者；为 null 时冰壶参与正常物理与伤害扫描。</summary>
        public PlayerController? Carrier { get; private set; }
        public bool IsCarried => Carrier != null && IsInstanceValid(Carrier);
        /// <summary>可被冰冻射线锁定：消失回收中的冰壶不再作为鼠标狙击目标。</summary>
        public bool IsLockTargetable => !_vanishing;
        public bool CanBePickedUp => !_vanishing && Carrier == null
            && _age >= PickupDelay && _age >= _pickupBlockedUntil
            && HorizontalSpeed <= PickupMaxSpeed
            && GetContactCount() > 0
            && Mathf.Abs(LinearVelocity.Y) <= 0.6f;
        public float HorizontalSpeed => new Vector2(LinearVelocity.X, LinearVelocity.Z).Length();
        public bool IsCarriedBy(PlayerController carrier) => carrier != null && Carrier == carrier && IsInstanceValid(Carrier);
        public int PowerLevel { get; set; }
        public float SizeScale { get; set; } = 1f;
        public Vector3 InitialVelocity { get; set; }
        public ulong SpawnStamp { get; set; }

        private float _age;
        private float _nextExceptionScan;
        private float _nextDebugLog = 0.5f;
        private float _nextBeamPushTime;
        private bool _vanishing;
        private float _pickupBlockedUntil;
        private uint _preCarryCollisionLayer;
        private uint _preCarryCollisionMask;
        private bool _preCarryFreeze;
        private CharacterRing? _pickupRing;
        private bool _pickupRingAvailable;
        private readonly Dictionary<ulong, float> _nextDamageTimes = new();

        private static readonly Color PickupAvailableColor = new Color(0.08f, 0.5f, 1f, 1f);
        private static readonly Color PickupUnavailableColor = new Color(1f, 0.04f, 0.08f, 1f);
        private float CarryForwardOffset => 0.5f + 0.55f * SizeScale;

        public override void _Ready()
        {
            AddToGroup("ultimateIceCurlStone");
            GravityScale = 1f;
            AxisLockLinearY = false;
            LockRotation = true;
            LinearDamp = 0.2f;
            AngularDamp = 1.2f;
            Mass = 2f * SizeScale * SizeScale;
            ContactMonitor = true;
            MaxContactsReported = 4;
            PhysicsMaterialOverride = new PhysicsMaterial
            {
                Friction = 0.06f,
                Bounce = 0.05f,
                Rough = false,
            };
            CollisionLayer = 8;
            CollisionMask = 1 | 8;
            LinearVelocity = InitialVelocity;

            BuildVisuals();
            ExcludePlayersFromPhysicalCollision();
        }

        public override void _ExitTree()
        {
            if (Carrier != null && IsInstanceValid(Carrier))
            {
                Carrier.NotifyCurlingStoneCarryEnded(this);
            }
        }

        public override void _PhysicsProcess(double delta)
        {
            if (_vanishing)
            {
                return;
            }

            var dt = (float)delta;
            _age += dt;
            UpdatePickupRing();

            // 被角色携带时仍保留重力与地面物理，只关闭伤害/攻击推力并沿地面跟随携带者。
            if (Carrier != null)
            {
                UpdateCarriedMotion();
                return;
            }

            if (Caster != null && IsInstanceValid(Caster) && Caster.UltimateDebugSmoke && _age >= _nextDebugLog)
            {
                _nextDebugLog += 1f;
                GD.Print($"[UltimateSmoke] iceCurlMoving age={_age:0.0} speed={LinearVelocity.Length():0.0} vel={LinearVelocity} pos={GlobalPosition} power={PowerLevel}");
            }

            if (LinearVelocity.Length() > 20f)
            {
                LinearVelocity = LinearVelocity.LimitLength(20f);
            }

            _nextExceptionScan -= dt;
            if (_nextExceptionScan <= 0f)
            {
                _nextExceptionScan = 0.75f;
                ExcludePlayersFromPhysicalCollision();
            }

            var speed = HorizontalSpeed;
            if (speed <= PickupMaxSpeed)
            {
                TryPickUpNearbyCarrier();
                if (Carrier != null)
                {
                    return;
                }
            }

            if (speed < 1.2f)
            {
                return;
            }

            ScanAndDamagePlayers(speed);
            ScanAndDamageDummies(speed);
        }

        /// <summary>
        /// 携带时冰壶仍贴地受重力影响；这里只控制水平速度，让它跟到携带者身前的目标点。
        /// 纵向坐标与重力完全交给 RigidBody3D，不做悬空吸附。
        /// </summary>
        private void UpdateCarriedMotion()
        {
            var carrier = Carrier;
            if (carrier == null)
            {
                return;
            }

            if (!IsInstanceValid(carrier))
            {
                ReleaseFromCarry(Vector3.Back, 0f);
                return;
            }

            var forward = new Vector3(Mathf.Sin(carrier.Rotation.Y), 0f, Mathf.Cos(carrier.Rotation.Y));
            var target = carrier.GlobalPosition + forward * CarryForwardOffset;
            var delta = target - GlobalPosition;
            delta.Y = 0f;

            var carrierVelocity = new Vector3(carrier.Velocity.X, 0f, carrier.Velocity.Z);
            var desired = carrierVelocity + delta * 8f;
            desired = desired.LimitLength(14f);

            // 保留竖直速度，继续受重力与地面支撑；只覆盖水平跟随速度。
            var verticalVelocity = LinearVelocity.Y;
            LinearVelocity = new Vector3(desired.X, verticalVelocity, desired.Z);
            AngularVelocity = Vector3.Zero;
        }

        private void UpdatePickupRing()
        {
            if (_pickupRing == null || !IsInstanceValid(_pickupRing))
            {
                return;
            }

            var available = CanBePickedUp;
            if (available == _pickupRingAvailable)
            {
                return;
            }

            _pickupRingAvailable = available;
            _pickupRing.SetTint(available ? PickupAvailableColor : PickupUnavailableColor);
        }

        private void TryPickUpNearbyCarrier()
        {
            if (!CanBePickedUp)
            {
                return;
            }

            // 只有正在跑动、处于可自由移动状态的角色才能顺势带起冰壶。
            var pickupRange = BaseRadius * SizeScale + PickupRadiusMargin;
            var pickupRangeSq = pickupRange * pickupRange;
            var verticalRange = 1.2f + 0.35f * SizeScale;
            PlayerController? best = null;
            var bestDistanceSq = pickupRangeSq;

            foreach (var group in new[] { "player", "trainingDummy" })
            {
                foreach (var node in GetTree().GetNodesInGroup(group))
                {
                    if (node is not PlayerController candidate || !IsInstanceValid(candidate)
                        || !candidate.CanPickUpCurlingStone)
                    {
                        continue;
                    }

                    var delta = candidate.GlobalPosition - GlobalPosition;
                    if (Mathf.Abs(delta.Y) > verticalRange)
                    {
                        continue;
                    }

                    var horizontal = new Vector2(delta.X, delta.Z);
                    var distanceSq = horizontal.LengthSquared();
                    if (distanceSq > bestDistanceSq)
                    {
                        continue;
                    }

                    best = candidate;
                    bestDistanceSq = distanceSq;
                }
            }

            if (best != null)
            {
                best.TryPickUpCurlingStone(this);
            }
        }

        public bool BeginCarry(PlayerController carrier)
        {
            if (carrier == null || !IsInstanceValid(carrier) || !CanBePickedUp || Carrier != null)
            {
                return false;
            }

            Carrier = carrier;
            _preCarryCollisionLayer = CollisionLayer;
            _preCarryCollisionMask = CollisionMask;
            _preCarryFreeze = Freeze;

            // 携带时不再冻结/悬空：保留重力、地面碰撞与低摩擦，只让其他物体在物理上忽略它。
            Freeze = false;
            CollisionLayer = 0;
            CollisionMask = 1;
            Sleeping = false;
            var verticalVelocity = LinearVelocity.Y;
            LinearVelocity = new Vector3(carrier.Velocity.X, verticalVelocity, carrier.Velocity.Z);
            AngularVelocity = Vector3.Zero;
            _nextExceptionScan = 0f;
            _nextBeamPushTime = 0f;
            _nextDamageTimes.Clear();
            ExcludePlayersFromPhysicalCollision();
            UpdatePickupRing();
            UpdateCarriedMotion();

            if (carrier.UltimateDebugSmoke
                || (Caster != null && IsInstanceValid(Caster) && Caster.UltimateDebugSmoke))
            {
                GD.Print($"[UltimateSmoke] iceCurlPickup carrier={carrier.Name} size={SizeScale} age={_age:0.0}");
            }

            return true;
        }

        /// <summary>
        /// 脱手飞出：恢复正常碰撞并只使用水平速度。方向由携带者朝向决定，速度取脱手瞬间的角色速度。
        /// </summary>
        public void ReleaseFromCarry(Vector3 direction, float speed)
        {
            var carrier = Carrier;
            if (carrier == null)
            {
                return;
            }

            Carrier = null;
            if (IsInstanceValid(carrier))
            {
                carrier.NotifyCurlingStoneCarryEnded(this);
            }

            if (_vanishing)
            {
                return;
            }

            direction.Y = 0f;
            if (direction.LengthSquared() < 0.0001f)
            {
                direction = Vector3.Back;
            }

            var launchDirection = direction.Normalized();
            var launchSpeed = Mathf.Max(0f, speed);

            // 脱手瞬间只沿水平方向把冰壶推出判定安全距离外，保留当前高度与重力状态。
            if (IsInstanceValid(carrier))
            {
                var safeDistance = BaseRadius * SizeScale + 0.95f;
                var displaced = carrier.GlobalPosition + launchDirection * safeDistance;
                GlobalPosition = new Vector3(displaced.X, GlobalPosition.Y, displaced.Z);
                GlobalRotation = new Vector3(0f, Mathf.Atan2(launchDirection.X, launchDirection.Z), 0f);
            }

            Freeze = _preCarryFreeze;
            CollisionLayer = _preCarryCollisionLayer;
            CollisionMask = _preCarryCollisionMask;
            Sleeping = false;
            LinearVelocity = launchDirection * launchSpeed;
            AngularVelocity = Vector3.Zero;
            _pickupBlockedUntil = _age + PickupCooldown;
            _nextExceptionScan = 0f;

            if ((carrier.UltimateDebugSmoke
                || (Caster != null && IsInstanceValid(Caster) && Caster.UltimateDebugSmoke))
                && IsInstanceValid(carrier))
            {
                GD.Print($"[UltimateSmoke] iceCurlRelease speed={launchSpeed:0.0} dir={direction} layer={CollisionLayer} mask={CollisionMask} freeze={Freeze}");
            }
        }

        private void BuildVisuals()
        {
            var shape = new CollisionShape3D
            {
                Name = "StoneShape",
                Shape = new CylinderShape3D
                {
                    Radius = BaseRadius * SizeScale,
                    Height = BaseHeight * SizeScale,
                },
            };
            AddChild(shape);

            // 使用用户提供的 CirnoCurlingStone 模型；模型原点在底部，这里平移到物理体中心。
            var modelScene = GD.Load<PackedScene>("res://gameAsset/models/bullet/curlingStone/cirno_curling_stone.gltf");
            if (modelScene != null)
            {
                var model = modelScene.Instantiate<Node3D>();
                model.Name = "CurlingStoneModel";
                model.Scale = Vector3.One * (ModelScale * SizeScale);
                model.Position = new Vector3(0f, -BaseHeight * SizeScale * 0.5f, 0f);
                FixCurlingStoneMaterials(model);
                AddChild(model);
            }

            var ringScene = GD.Load<PackedScene>("res://scenes/vfx/character/characterRing.tscn");
            if (ringScene?.Instantiate() is CharacterRing ring)
            {
                ring.Name = "PickupIndicator";
                ring.Diameter = 3.2f * SizeScale;
                ring.Tint = PickupUnavailableColor;
                AddChild(ring);
                _pickupRing = ring;
            }
        }

        /// <summary>
        /// 资产自带的 Outline 是一个向外膨胀的深色壳。当前 glTF 的描边壳无法在 Godot 里作为正确的
        /// 反向描边工作：保持背面剔除时它会盖住蓝色主体，改成 Front/Disabled 后同样无法得到正常轮廓。
        /// 运行时识别并透明化这条坏描边面，保留冰壶主体材质、纹理与正常投影。
        /// </summary>
        private void FixCurlingStoneMaterials(Node3D model)
        {
            foreach (var node in model.FindChildren("*", "MeshInstance3D", true, false))
            {
                if (node is not MeshInstance3D meshInstance || meshInstance.Mesh == null)
                {
                    continue;
                }

                for (var i = 0; i < meshInstance.Mesh.GetSurfaceCount(); i++)
                {
                    if (meshInstance.GetActiveMaterial(i) is not BaseMaterial3D material)
                    {
                        continue;
                    }

                    var isOutline = material.ResourceName.Contains("Outline", StringComparison.OrdinalIgnoreCase)
                        || (material.AlbedoColor.R < 0.04f && material.AlbedoColor.G < 0.04f && material.AlbedoColor.B < 0.06f);
                    if (!isOutline)
                    {
                        continue;
                    }

                    var fixedMaterial = (BaseMaterial3D)material.Duplicate();
                    // 该描边壳在当前 glTF 资产中无法作为一个正确的反向外壳工作：
                    // 无论按背面还是前面剔除，它都会把冰壶主体大面积遮黑。直接透明化这条坏描边层。
                    fixedMaterial.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
                    fixedMaterial.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
                    fixedMaterial.AlbedoColor = new Color(0.045f, 0.075f, 0.12f, 0f);
                    fixedMaterial.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
                    meshInstance.SetSurfaceOverrideMaterial(i, fixedMaterial);
                    if (Caster != null && IsInstanceValid(Caster) && Caster.UltimateDebugSmoke)
                    {
                        GD.Print($"[UltimateSmoke] iceCurlOutlineHidden surface={i} name={material.ResourceName}");
                    }
                }
            }
        }

        private void ExcludePlayersFromPhysicalCollision()
        {
            foreach (var group in new[] { "player", "trainingDummy" })
            {
                foreach (var node in GetTree().GetNodesInGroup(group))
                {
                    // 木桩的 C# 包装类继承自 Node3D，但底层仍是 CharacterBody3D；
                    // 这里直接传 Node，让引擎按真实物理体添加碰撞例外。
                    if (node != null)
                    {
                        AddCollisionExceptionWith(node);
                    }
                }
            }
        }

        private void ScanAndDamagePlayers(float speed)
        {
            if (_vanishing || Carrier != null || Caster == null || !IsInstanceValid(Caster))
            {
                return;
            }

            var radius = BaseRadius * SizeScale;
            var hitDistance = radius + 0.78f;
            foreach (var group in new[] { "player", "trainingDummy" })
            {
                foreach (var node in GetTree().GetNodesInGroup(group))
                {
                    if (node is not PlayerController target || !IsInstanceValid(target) || target.IsDead)
                    {
                        continue;
                    }

                    if (target == Caster && _age < 0.45f)
                    {
                        continue;
                    }

                    var delta = target.GlobalPosition - GlobalPosition;
                    var horizontal = new Vector2(delta.X, delta.Z).Length();
                    if (horizontal > hitDistance || Mathf.Abs(delta.Y) > 1.45f)
                    {
                        continue;
                    }

                    var id = target.GetInstanceId();
                    if (_nextDamageTimes.TryGetValue(id, out var nextTime) && _age < nextTime)
                    {
                        continue;
                    }

                    _nextDamageTimes[id] = _age + 0.9f;

                    var isEnemy = Caster.IsHostileTo(target);
                    // 冰壶攻击不分敌我：无论由谁推出，只要目标被击飞就造成伤害。
                    // 敌方受击仍只为施法者提供 P 点，命中自己/同队不额外加 P。
                    var damage = Mathf.Clamp(6f + speed * 1.8f, 8f, 45f) * (PowerLevel >= 1 ? 1.5f : 1f);
                    var horizontalSpeed = Mathf.Clamp(speed * 0.85f, 2.5f, 12f) * (PowerLevel >= 4 ? 1.35f : 1f);
                    var upwardSpeed = Mathf.Clamp(speed * 0.45f, 2.5f, 6f) * (PowerLevel >= 4 ? 1.25f : 1f);

                    var direction = new Vector3(LinearVelocity.X, 0f, LinearVelocity.Z);
                    if (direction.LengthSquared() < 0.001f)
                    {
                        direction = target.GlobalPosition - GlobalPosition;
                    }

                    if (target.ReceiveUltimateLaunch(damage, direction, horizontalSpeed, upwardSpeed, 1.8f))
                    {
                        if (Caster.UltimateDebugSmoke)
                        {
                            GD.Print($"[UltimateSmoke] iceCurlHit {target.Name} damage={damage} speed={speed:0.0} power={PowerLevel}");
                        }

                        if (isEnemy && damage > 0f)
                        {
                            Caster.AddPowerFromDamage(damage);
                        }
                    }
                }
            }
        }

        private void ScanAndDamageDummies(float speed)
        {
            if (_vanishing || Carrier != null)
            {
                return;
            }

            var radius = BaseRadius * SizeScale;
            var hitDistance = radius + 0.78f;
            foreach (var node in GetTree().GetNodesInGroup("trainingDummy"))
            {
                if (node is not TrainingDummy dummy || dummy.IsDead)
                {
                    continue;
                }

                var delta = dummy.GlobalPosition - GlobalPosition;
                var horizontal = new Vector2(delta.X, delta.Z).Length();
                if (horizontal > hitDistance || Mathf.Abs(delta.Y) > 1.45f)
                {
                    continue;
                }

                var id = dummy.GetInstanceId();
                if (_nextDamageTimes.TryGetValue(id, out var nextTime) && _age < nextTime)
                {
                    continue;
                }

                _nextDamageTimes[id] = _age + 0.9f;
                var damage = Mathf.Clamp(6f + speed * 1.8f, 8f, 45f) * (PowerLevel >= 1 ? 1.5f : 1f);
                dummy.TakeDamage(damage);
                if (Caster != null && IsInstanceValid(Caster))
                {
                    if (Caster.UltimateDebugSmoke)
                    {
                        GD.Print($"[UltimateSmoke] iceCurlHit {dummy.Name} damage={damage} speed={speed:0.0} power={PowerLevel}");
                    }

                    Caster.AddPowerFromDamage(damage);
                }
            }
        }

        /// <summary>普通远程弹体命中时推动冰壶；direction 为弹体飞行方向。</summary>
        public void ApplyAttackPush(PlayerController? attacker, Vector3 direction, float power)
        {
            if (_vanishing || Carrier != null)
            {
                return;
            }

            direction.Y = 0f;
            if (direction.LengthSquared() < 0.001f)
            {
                return;
            }

            var impulse = direction.Normalized() * (4.2f * Mathf.Clamp(power, 0.5f, 3f) * Mass);
            ApplyCentralImpulse(impulse);
        }

        /// <summary>近战命中时沿攻击方向推动冰壶。</summary>
        public void ApplyMeleePush(PlayerController? attacker, Vector3 direction, float power)
        {
            ApplyAttackPush(attacker, direction, power);
        }

        /// <summary>冰冻射线等持续光束使用：以固定间隔连续给冰壶施加推力，避免每帧叠加成巨大冲量。</summary>
        public void ApplyContinuousPush(Vector3 direction, float power)
        {
            if (_vanishing || Carrier != null || _age < _nextBeamPushTime)
            {
                return;
            }

            _nextBeamPushTime = _age + 0.15f;
            direction.Y = 0f;
            if (direction.LengthSquared() < 0.001f)
            {
                return;
            }

            ApplyCentralImpulse(direction.Normalized() * (2.2f * Mathf.Clamp(power, 0.2f, 1.5f) * Mass));
        }

        public void BeginVanish()
        {
            if (_vanishing || Carrier != null)
            {
                return;
            }

            _vanishing = true;
            if (Caster != null && IsInstanceValid(Caster) && Caster.UltimateDebugSmoke)
            {
                GD.Print("[UltimateSmoke] iceCurlOldestVanish");
            }

            if (_pickupRing != null && IsInstanceValid(_pickupRing))
            {
                _pickupRing.QueueFree();
            }

            _pickupRing = null;
            _pickupRingAvailable = false;
            Freeze = true;
            CollisionLayer = 0;
            CollisionMask = 0;
            var tween = CreateTween().SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);
            tween.TweenProperty(this, "scale", Vector3.One * 0.02f, 0.24f);
            tween.TweenCallback(Callable.From(QueueFree));
        }
    }
}
