using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 冷冻光束的一道射线柱：头部为原创 freezeBeam 模型的 orb，胶囊向后延伸；
    /// 发射时长度从 0 生长到目标值；飞行中周期判定穿透伤害，命中敌人或穿过静态场景时从尾端缩短；
    /// 长度耗尽或飞行到最大距离后先收束尾段，再令 orb 闪光、收缩并留下冰爆。
    /// </summary>
    public partial class FreezingBeamProjectile : Node3D
    {
        [Export] public float Length { get; set; } = 7f;
        [Export] public float Speed { get; set; } = 10f;
        [Export] public float MaxTravel { get; set; } = 18f;
        [Export] public float WidthScale { get; set; } = 1f;
        [Export] public float HitRadius { get; set; } = 0.27f;
        [Export] public float Damage { get; set; } = 12f;
        [Export] public float DamageInterval { get; set; } = 0.15f;
        [Export] public float LengthLossPerHit { get; set; } = 0.75f;
        [Export] public float TrailInterval { get; set; } = 0.18f;
        [Export] public float VanishCollapseTime { get; set; } = 0.24f;
        [Export] public float VanishFlashTime { get; set; } = 0.06f;
        [Export] public float VanishFadeTime { get; set; } = 0.18f;
        [Export] public bool TrailSnowballs { get; set; }

        public PlayerController? Shooter { get; set; }
        public Vector3 Direction { get; set; } = Vector3.Forward;

        private const float CapsuleMeshSpan = 1.76f;
        private const float CapsuleMeshTail = 1.58f;
        private const float TrailDamage = 6f;
        private const float EnvironmentProbeSpacing = 0.10f;
        private const int EnvironmentProbeMaxSamples = 32;

        private static readonly Color[] TrailPalette =
        {
            new(0.92f, 0.97f, 1f),
            new(0.30f, 0.70f, 1.00f),
            new(0.55f, 0.90f, 1.00f),
            new(0.70f, 0.84f, 1.00f),
            new(0.82f, 0.94f, 1.00f),
        };

        private Node3D _model;
        private Node3D _capsule;
        private PackedScene? _snowballScene;
        private float _targetLength;
        private float _length;
        private float _visualLength;
        private float _travel;
        private float _damageTimer;
        private float _trailTimer;
        private bool _grown;
        private bool _vanishing;
        private SphereShape3D _environmentProbeShape;
        private PhysicsShapeQueryParameters3D _environmentProbe;

        public override void _Ready()
        {
            Direction = new Vector3(Direction.X, 0f, Direction.Z);
            Direction = Direction.LengthSquared() > 0.0001f ? Direction.Normalized() : Vector3.Forward;
            Rotation = new Vector3(0f, Mathf.Atan2(Direction.X, Direction.Z), 0f);

            _targetLength = Mathf.Max(Length, 0.05f);
            _length = 0f;
            _visualLength = 0f;
            _damageTimer = 0f;
            _trailTimer = 0.10f;
            _snowballScene = TrailSnowballs
                ? GD.Load<PackedScene>("res://scenes/bullets/perfectFreezeSnowball.tscn")
                : null;
            _environmentProbeShape = new SphereShape3D
            {
                Radius = Mathf.Max(0.10f, HitRadius * 0.5f),
            };
            _environmentProbe = new PhysicsShapeQueryParameters3D
            {
                Shape = _environmentProbeShape,
                CollideWithBodies = true,
                CollideWithAreas = false,
                CollisionMask = uint.MaxValue,
            };

            _model = GetNodeOrNull<Node3D>("Model");
            if (_model == null)
            {
                var modelScene = GD.Load<PackedScene>("res://gameAsset/models/bullet/freezeBeam/freezeBeam.gltf");
                if (modelScene != null)
                {
                    _model = modelScene.Instantiate<Node3D>();
                    _model.Name = "Model";
                    AddChild(_model);
                }
            }

            if (_model == null)
            {
                QueueFree();
                return;
            }

            _capsule = _model.FindChild("BeamCapsule", true, false) as Node3D;
            if (_capsule == null)
            {
                QueueFree();
                return;
            }

            var width = Mathf.Max(WidthScale, 0.1f);
            // 从一个小光点开始，随长度一起放大，避免整条射线瞬间跳出。
            _model.Scale = new Vector3(width * 0.28f, width * 0.28f, 1f);
            ApplyVisualLength(0f);
        }

        public override void _PhysicsProcess(double delta)
        {
            if (_vanishing)
            {
                return;
            }

            if (Shooter == null || !IsInstanceValid(Shooter))
            {
                BeginVanish();
                return;
            }

            var dt = (float)delta;
            var step = Mathf.Max(Speed, 0f) * dt;

            // 从第一帧起头部就以正常飞行速度前进；尾段在其身后同步伸长。
            var previousHead = GlobalPosition;
            GlobalPosition += Direction * step;
            var environmentLoss = MeasureEnvironmentPenetration(previousHead, GlobalPosition, step);
            if (environmentLoss > 0.0001f)
            {
                var vanished = ApplyLengthLoss(environmentLoss);
                if (Shooter.UltimateDebugSmoke)
                {
                    GD.Print($"[UltimateSmoke] freezingBeamEnv loss={environmentLoss:0.00} length={_length:0.0} target={_targetLength:0.0}");
                }

                if (vanished)
                {
                    BeginVanish();
                    return;
                }
            }

            if (!_grown)
            {
                _length = Mathf.Min(_length + step, _targetLength);
                var width = Mathf.Max(WidthScale, 0.1f);
                var growth01 = _targetLength > 0.0001f
                    ? Mathf.Clamp(_length / _targetLength, 0f, 1f)
                    : 1f;
                var widthFactor = Mathf.Lerp(0.28f, 1f, growth01);
                _model.Scale = new Vector3(width * widthFactor, width * widthFactor, 1f);
            }

            _damageTimer -= dt;
            if (_damageTimer <= 0f)
            {
                _damageTimer = Mathf.Max(DamageInterval, 0.02f);
                if (_length > 0.02f)
                {
                    var head = GlobalPosition;
                    var tail = head - Direction * _length;
                    var hits = Shooter.ApplyFreezingBeamTick(tail, head, HitRadius, Damage);
                    if (hits > 0)
                    {
                        var loss = hits * Mathf.Max(LengthLossPerHit, 0f);
                        var vanished = ApplyLengthLoss(loss);
                        if (Shooter.UltimateDebugSmoke)
                        {
                            GD.Print($"[UltimateSmoke] freezingBeamHit hits={hits} length={_length:0.0} target={_targetLength:0.0}");
                        }

                        if (vanished)
                        {
                            BeginVanish();
                            return;
                        }
                    }
                }
            }

            if (!_grown && _length >= _targetLength - 0.02f)
            {
                _length = _targetLength;
                if (_length <= 0.02f)
                {
                    BeginVanish();
                    return;
                }

                _grown = true;
                _travel = 0f;
                var width = Mathf.Max(WidthScale, 0.1f);
                _model.Scale = new Vector3(width, width, 1f);
            }

            if (_grown)
            {
                _travel += step;
                if (_travel >= MaxTravel)
                {
                    BeginVanish();
                    return;
                }

                if (TrailSnowballs)
                {
                    _trailTimer -= dt;
                    if (_trailTimer <= 0f)
                    {
                        _trailTimer = Mathf.Max(TrailInterval, 0.03f);
                        SpawnTrailSnowball();
                    }
                }
            }

            _visualLength = _grown
                ? Mathf.MoveToward(_visualLength, _length, 18f * dt)
                : _length;
            ApplyVisualLength(_visualLength);
        }

        /// <summary>按头部穿过的静态场景距离缩短射线；角色、木桩、冰壶等动态物体不计入。</summary>
        private float MeasureEnvironmentPenetration(Vector3 from, Vector3 to, float distance)
        {
            if (_environmentProbe == null || distance <= 0.0001f)
            {
                return 0f;
            }

            var samples = Mathf.Clamp(Mathf.CeilToInt(distance / EnvironmentProbeSpacing), 1, EnvironmentProbeMaxSamples);
            var space = GetWorld3D().DirectSpaceState;
            var inside = 0;
            for (var i = 0; i < samples; i++)
            {
                var t = (i + 0.5f) / samples;
                _environmentProbe.Transform = new Transform3D(Basis.Identity, from + (to - from) * t);
                var overlaps = space.IntersectShape(_environmentProbe, 16);
                foreach (var overlap in overlaps)
                {
                    if (overlap["collider"].As<GodotObject>() is StaticBody3D)
                    {
                        inside++;
                        break;
                    }
                }
            }

            return distance * inside / samples;
        }

        private bool ApplyLengthLoss(float loss)
        {
            if (loss > 0f)
            {
                _targetLength = Mathf.Max(0f, _targetLength - loss);
                if (_grown)
                {
                    _length = Mathf.Max(0f, _length - loss);
                }
                else
                {
                    // 生长阶段先削减最终长度；已经伸出的部分不因一次缩短而瞬间归零。
                    _length = Mathf.Min(_length, _targetLength);
                }
            }

            return _targetLength <= 0.02f || (_grown && _length <= 0.02f);
        }

        private void ApplyVisualLength(float length)
        {
            if (_capsule == null)
            {
                return;
            }

            var visibleLength = Mathf.Max(length, 0.001f);
            var capsuleScale = visibleLength / CapsuleMeshSpan;
            _capsule.Scale = new Vector3(1f, 1f, capsuleScale);
            // 保持胶囊前端固定在 orb 内部，只让尾端随长度缩短而前移。
            _capsule.Position = new Vector3(0f, 0f, -visibleLength + CapsuleMeshTail * capsuleScale);
        }

        private void SpawnTrailSnowball()
        {
            if (_snowballScene == null || Shooter == null || !IsInstanceValid(Shooter))
            {
                return;
            }

            var parent = GetParent();
            if (parent == null || _snowballScene.Instantiate() is not PerfectFreezeSnowball ball)
            {
                return;
            }

            parent.AddChild(ball);
            var tail = GlobalPosition - Direction * _length;
            var right = new Vector3(Direction.Z, 0f, -Direction.X);
            ball.GlobalPosition = tail
                - Direction * 0.18f
                + right * (float)GD.RandRange(-0.28f, 0.28f)
                + Vector3.Up * (float)GD.RandRange(-0.22f, 0.22f);
            ball.Shooter = Shooter;
            ball.IgnoreAllies = true;
            ball.Setup(
                TrailPalette[(int)(GD.Randi() % (uint)TrailPalette.Length)],
                (float)GD.RandRange(0.72f, 0.96f),
                TrailDamage);

            // 复用完美冻结二阶段：先冻结停留，再向随机方向加速飞散。
            ball.Freeze();
            ReleaseTrailSnowballLater(GetTree(), ball, (float)GD.RandRange(0.45f, 0.85f));
        }

        private static async void ReleaseTrailSnowballLater(SceneTree tree, PerfectFreezeSnowball ball, float delay)
        {
            if (tree == null)
            {
                return;
            }

            await tree.ToSignal(tree.CreateTimer(delay), SceneTreeTimer.SignalName.Timeout);
            if (!IsInstanceValid(ball) || !ball.IsActive)
            {
                return;
            }

            var vertical = (float)GD.RandRange(-1f, 1f);
            var horizontal = Mathf.Sqrt(Mathf.Max(0f, 1f - vertical * vertical));
            var yaw = (float)GD.RandRange(0f, Mathf.Tau);
            var direction = new Vector3(
                Mathf.Cos(yaw) * horizontal,
                vertical,
                Mathf.Sin(yaw) * horizontal).Normalized();
            var targetSpeed = (float)GD.RandRange(5.5f, 8.5f);
            var rampTime = (float)GD.RandRange(0.45f, 0.80f);
            ball.Release(direction, targetSpeed / Mathf.Max(rampTime, 0.05f), targetSpeed);
        }

        private void BeginVanish()
        {
            if (_vanishing)
            {
                return;
            }

            _vanishing = true;
            SetPhysicsProcess(false);
            if (Shooter != null && IsInstanceValid(Shooter) && Shooter.UltimateDebugSmoke)
            {
                GD.Print($"[UltimateSmoke] freezingBeamVanish travel={_travel:0.0} length={_length:0.0}");
            }

            if (_model == null)
            {
                QueueFree();
                return;
            }

            var width = Mathf.Max(_model.Scale.X, 0.05f);
            var tween = CreateTween();
            // 先让尾段向 orb 迅速收束，再让 orb 闪亮、缩小并爆出冰晶。
            tween.TweenMethod(
                    Callable.From<float>(value =>
                    {
                        _visualLength = value;
                        ApplyVisualLength(value);
                    }),
                    _visualLength,
                    0f,
                    VanishCollapseTime)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.InOut);
            tween.TweenCallback(Callable.From(SpawnVanishBurst));
            tween.TweenProperty(_model, "scale", new Vector3(width * 1.14f, width * 1.14f, 1f), VanishFlashTime)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(_model, "scale", Vector3.Zero, VanishFadeTime)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.In);
            tween.TweenCallback(Callable.From(QueueFree));
        }

        private void SpawnVanishBurst()
        {
            SpawnTransientVfx(
                "res://scenes/vfx/snowEffect/snowImpactStar.tscn",
                GlobalPosition,
                Mathf.Max(0.9f, WidthScale * 0.95f));
            SpawnTransientVfx(
                "res://scenes/vfx/snowEffect/snowShockwave.tscn",
                GlobalPosition,
                Mathf.Max(0.5f, WidthScale * 0.48f));
        }

        private void SpawnTransientVfx(string path, Vector3 position, float scale)
        {
            var parent = GetParent();
            if (parent == null)
            {
                return;
            }

            var scene = GD.Load<PackedScene>(path);
            if (scene == null || scene.Instantiate() is not Node3D effect)
            {
                return;
            }

            parent.AddChild(effect);
            effect.GlobalPosition = position;
            effect.Scale = Vector3.One * scale;
        }
    }
}
