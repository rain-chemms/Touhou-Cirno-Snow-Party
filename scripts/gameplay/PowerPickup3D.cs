using Godot;
using System.Collections.Generic;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 被击倒时从角色身体爆出的3D P点：作为刚体与地面、场景道具发生碰撞和弹跳；
    /// 进入角色的球形拾取范围后飞向角色，接触到角色后增加P点并缩小渐隐。
    /// </summary>
    public partial class PowerPickup3D : RigidBody3D
    {
        [Export] public float PickupDelay { get; set; } = 0.25f;
        [Export] public float FlyStartSpeed { get; set; } = 6f;
        [Export] public float FlyAcceleration { get; set; } = 42f;
        [Export] public float FlyMaxSpeed { get; set; } = 30f;
        [Export] public float FlyReachDistance { get; set; } = 0.32f;
        [Export] public float CollectShrinkTime { get; set; } = 0.18f;

        public float Amount { get; private set; } = 1f;

        /// <summary>未被拾取、仍可被拾取范围发现。</summary>
        public bool IsAvailableForPickup => !_collected && _flyTarget == null && !IsQueuedForDeletion();

        /// <summary>正在飞向某个角色。</summary>
        public bool IsAttracting => !_collected && _flyTarget != null;

        // pPoint.gltf 原始宽度约 0.82m；用基础缩放把它调整到场景中的合适体积
        private const float BaseModelScale = 0.5f;

        // 恢复P点越多，P点模型越大：0.10P→约0.55倍，0.50P→约1.0倍，1.00P→约1.55倍
        private const float ModelGrowthBase = 0.45f;
        private const float ModelGrowthPerPower = 1.1f;

        private float _age;
        private bool _collected;
        private PlayerController _flyTarget;
        private float _flySpeed;
        private Node3D _model;
        private readonly List<GeometryInstance3D> _geometries = new();
        private Tween _squashTween;
        private Tween _collectTween;

        public override void _Ready()
        {
            AddToGroup("powerPickup");
            _model = GetNodeOrNull<Node3D>("Model");

            foreach (var node in FindChildren("*", "GeometryInstance3D", true, false))
            {
                if (node is GeometryInstance3D geometry)
                {
                    _geometries.Add(geometry);
                }
            }

            ContactMonitor = true;
            MaxContactsReported = 4;
            ContinuousCd = true;
            GravityScale = 1.2f;

            PhysicsMaterialOverride = new PhysicsMaterial
            {
                Bounce = 0.65f,
                Friction = 0.08f,
            };

            BodyEntered += OnBodyEntered;
        }

        public static PowerPickup3D Spawn(Node3D source, float amount)
        {
            if (source == null || !source.IsInsideTree() || amount <= 0f)
            {
                return null;
            }

            var scene = GD.Load<PackedScene>("res://scenes/pickups/powerPickup.tscn");
            if (scene == null)
            {
                return null;
            }

            var parent = source.GetTree().CurrentScene ?? source.GetParent();
            if (parent == null)
            {
                return null;
            }

            var pickup = scene.Instantiate<PowerPickup3D>();
            parent.AddChild(pickup);
            pickup.Setup(amount, source.GlobalPosition + Vector3.Up * 1.0f);
            return pickup;
        }

        public void Setup(float amount, Vector3 origin)
        {
            Amount = Mathf.Max(0.01f, amount);
            GlobalPosition = origin;

            var angle = (float)GD.RandRange(0f, Mathf.Tau);
            var horizontal = (float)GD.RandRange(2.4, 3.8);
            LinearVelocity = new Vector3(
                Mathf.Cos(angle) * horizontal,
                (float)GD.RandRange(3.5, 5.0),
                Mathf.Sin(angle) * horizontal);

            // 恢复P点越多，P点物体越大
            var growth = ModelGrowthBase + Amount * ModelGrowthPerPower;
            Scale = Vector3.One * (BaseModelScale * growth);
        }

        public override void _PhysicsProcess(double delta)
        {
            if (_collected)
            {
                return;
            }

            var dt = (float)delta;
            _age += dt;

            if (_flyTarget != null)
            {
                UpdateFlight(dt);
                return;
            }

            if (_age < PickupDelay)
            {
                return;
            }

            var target = FindPickupTarget();
            if (target != null)
            {
                BeginFlight(target);
            }
        }

        /// <summary>寻找球形拾取范围内最近的非眩晕角色；潜行角色的球形范围更大。</summary>
        private PlayerController FindPickupTarget()
        {
            PlayerController best = null;
            var bestDistance = float.MaxValue;

            foreach (var group in new[] { "player", "trainingDummy" })
            {
                foreach (var node in GetTree().GetNodesInGroup(group))
                {
                    if (node is not PlayerController pc || !IsInstanceValid(pc) || pc.IsDead || pc.IsDazed)
                    {
                        continue;
                    }

                    var distance = pc.PickupCenter.DistanceTo(GlobalPosition);
                    if (distance > pc.CurrentPickupRadius || distance >= bestDistance)
                    {
                        continue;
                    }

                    best = pc;
                    bestDistance = distance;
                }
            }

            return best;
        }

        private void BeginFlight(PlayerController target)
        {
            _flyTarget = target;
            _flySpeed = FlyStartSpeed;

            // 冻结刚体后由脚本控制飞行；暂时不再参与刚体碰撞和 Bot 追取
            FreezeMode = FreezeModeEnum.Kinematic;
            Freeze = true;
            CollisionMask = 0;
            RemoveFromGroup("powerPickup");
            _squashTween?.Kill();
            if (_model != null)
            {
                _model.Scale = Vector3.One;
            }
        }

        private void UpdateFlight(float dt)
        {
            if (_flyTarget == null || !IsInstanceValid(_flyTarget) || _flyTarget.IsDead || _flyTarget.IsDazed)
            {
                ReleaseFlight();
                return;
            }

            var targetCenter = _flyTarget.PickupCenter;
            _flySpeed = Mathf.Min(FlyMaxSpeed, _flySpeed + FlyAcceleration * dt);
            GlobalPosition = GlobalPosition.MoveToward(targetCenter, _flySpeed * dt);

            if (GlobalPosition.DistanceTo(targetCenter) <= FlyReachDistance)
            {
                Collect(_flyTarget);
            }
        }

        /// <summary>目标在飞行中失去拾取资格时恢复刚体下落。</summary>
        private void ReleaseFlight()
        {
            _flyTarget = null;
            _flySpeed = 0f;

            Freeze = false;
            CollisionMask = 1;
            AddToGroup("powerPickup");

            var angle = (float)GD.RandRange(0f, Mathf.Tau);
            LinearVelocity = new Vector3(Mathf.Cos(angle) * 2f, 2.5f, Mathf.Sin(angle) * 2f);
        }

        /// <summary>接触角色：先结算P点，再让P点缩小渐隐回收。</summary>
        private void Collect(PlayerController target)
        {
            if (_collected)
            {
                return;
            }

            _collected = true;
            _flyTarget = null;
            target.AddPower(Amount);

            CollisionMask = 0;
            RemoveFromGroup("powerPickup");
            _squashTween?.Kill();

            if (_collectTween != null && _collectTween.IsValid())
            {
                _collectTween.Kill();
            }

            _collectTween = CreateTween();
            _collectTween.SetParallel(true);
            _collectTween.TweenProperty(this, "scale", Vector3.Zero, CollectShrinkTime)
                .SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);
            foreach (var geometry in _geometries)
            {
                if (geometry != null && IsInstanceValid(geometry))
                {
                    _collectTween.TweenProperty(geometry, "transparency", 1f, CollectShrinkTime)
                        .SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);
                }
            }

            _collectTween.SetParallel(false);
            _collectTween.TweenCallback(Callable.From(QueueFree));
        }

        private void OnBodyEntered(Node body)
        {
            if (_collected || _flyTarget != null)
            {
                return;
            }

            var impactSpeed = Mathf.Abs(LinearVelocity.Y);
            if (impactSpeed > 0.4f)
            {
                PlayBounceSquash(impactSpeed);
            }
        }

        private void PlayBounceSquash(float impactSpeed)
        {
            if (_model == null)
            {
                return;
            }

            var strength = Mathf.Clamp(impactSpeed / 6f, 0.35f, 1f);
            var squash = new Vector3(1f + 0.28f * strength, 1f - 0.32f * strength, 1f + 0.28f * strength);
            var stretch = new Vector3(1f - 0.10f * strength, 1f + 0.16f * strength, 1f - 0.10f * strength);

            _squashTween?.Kill();
            _squashTween = CreateTween();
            _squashTween.TweenProperty(_model, "scale", squash, 0.045f)
                .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            _squashTween.TweenProperty(_model, "scale", stretch, 0.09f)
                .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            _squashTween.TweenProperty(_model, "scale", Vector3.One, 0.2f)
                .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
        }
    }
}
