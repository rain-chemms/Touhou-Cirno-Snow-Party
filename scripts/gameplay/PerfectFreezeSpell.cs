using Godot;
using System.Collections.Generic;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 完美冻结符卡流程：
    /// 1) 前摇：施法者播放蓄力动作；
    /// 2) 从施法者头顶持续向随机方向发射彩色雪球（不受重力，飞行阶段穿透角色但会被障碍物/地面拦截）；
    /// 3) 停止发射后，从施法者身边爆开一道冲击波；
    /// 4) 冲击波结束后，未被击中的雪球全部定住、变白一小段时间；
    /// 5) 释放：所有雪球保持白色，从静止沿随机方向逐渐加速飞行（不受重力），命中角色、障碍物或地面后消失（不反弹）；
    /// 6) 后摇：角色保持施法收招姿势一段时间。
    /// </summary>
    public partial class PerfectFreezeSpell : Node3D
    {
        public const float WindupDuration = 0.7f;
        public const float EmissionDuration = 1.8f;
        public const float ShockwaveDuration = 0.45f;
        public const float FreezeDuration = 0.7f;
        public const float RecoveryDuration = 0.45f;
        public const float TotalDuration = WindupDuration + EmissionDuration + ShockwaveDuration + FreezeDuration + RecoveryDuration;

        // 冲击波特效独占一层，头像摄像机在 CullMask 中排除这一层：
        // 主游戏画面仍然显示完整冲击波，小头像里不会被巨大透明球/环糊满。
        public const uint PortraitExcludedVfxLayer = 1u << 19;

        private const float SpawnHeight = 2.15f;
        private const int BaseSnowballCount = 60;
        private const float BaseDamage = 6f;

        // 冲击波只做无伤害击飞：范围与视觉爆炸球接近，越靠中心击飞力越大。
        private const float ShockwaveRadius = 10f;
        private const float ShockwaveKnockbackMax = 5f;
        private const float ShockwaveKnockbackMin = 2f;
        private static readonly string[] ShockwaveTargetGroups = { "player", "trainingDummy" };

        private static readonly Color[] Palette =
        {
            new(1.00f, 0.97f, 0.88f),
            new(0.20f, 0.75f, 1.00f),
            new(0.35f, 0.95f, 0.45f),
            new(1.00f, 0.85f, 0.15f),
            new(1.00f, 0.35f, 0.55f),
            new(1.00f, 0.50f, 0.15f),
            new(0.65f, 0.35f, 1.00f),
            new(0.35f, 0.50f, 1.00f),
        };

        private enum Stage
        {
            Windup,
            Emitting,
            Shockwave,
            Freezing,
            Recovering,
            Finished,
        }

        private readonly RandomNumberGenerator _rng = new();
        private readonly List<PerfectFreezeSnowball> _snowballs = new();
        private PackedScene _snowballScene;
        private PlayerController _caster;
        private int _powerLevel;
        private int _totalBalls;
        private float _damage;
        private float _speedBonus = 1f;
        private float _windupElapsed;
        private float _emissionElapsed;
        private int _emitted;
        private float _shockwaveElapsed;
        private float _freezeElapsed;
        private float _recoveryElapsed;
        private Stage _stage = Stage.Windup;
        private bool _finished;
        private bool _detached;

        /// <summary>冲击波已经生成，之后的阶段不再依赖施法者节点或输入。</summary>
        public bool HasShockwaveStarted => _stage is Stage.Shockwave or Stage.Freezing or Stage.Recovering;

        public event System.Action<PerfectFreezeSpell> WindupFinished;
        public event System.Action<PerfectFreezeSpell> ShockwaveStarted;
        public event System.Action<PerfectFreezeSpell> ShockwaveEnded;
        public event System.Action<PerfectFreezeSpell> Released;
        public event System.Action<PerfectFreezeSpell> Finished;

        public override void _Ready()
        {
            _rng.Randomize();
            _snowballScene = GD.Load<PackedScene>("res://scenes/bullets/perfectFreezeSnowball.tscn");
        }

        public void Begin(PlayerController caster, int powerLevel)
        {
            _caster = caster;
            _powerLevel = Mathf.Clamp(powerLevel, 0, 4);
            _totalBalls = BaseSnowballCount + _powerLevel * 5;
            _damage = BaseDamage + _powerLevel * 0.6f;
            _speedBonus = 1f + _powerLevel * 0.04f;
        }

        public override void _PhysicsProcess(double delta)
        {
            if (_finished)
            {
                return;
            }

            if (!_detached && (_caster == null || !IsInstanceValid(_caster) || _snowballScene == null))
            {
                if (_snowballScene != null && HasShockwaveStarted)
                {
                    DetachFromCaster();
                }
                else
                {
                    Cancel(true);
                    return;
                }
            }

            var dt = (float)delta;

            // 前摇：角色播放蓄力动作，尚未开始发射。
            if (_stage == Stage.Windup)
            {
                _windupElapsed += dt;
                if (_windupElapsed < WindupDuration)
                {
                    return;
                }

                _stage = Stage.Emitting;
                WindupFinished?.Invoke(this);
            }

            if (_stage == Stage.Emitting)
            {
                _emissionElapsed += dt;
                var due = _emissionElapsed >= EmissionDuration
                    ? _totalBalls
                    : Mathf.Min(_totalBalls, Mathf.FloorToInt(_totalBalls * (_emissionElapsed / EmissionDuration)));
                while (_emitted < due)
                {
                    SpawnSnowball();
                    _emitted++;
                }

                if (_emissionElapsed >= EmissionDuration)
                {
                    _stage = Stage.Shockwave;
                    _shockwaveElapsed = 0f;
                    SpawnShockwave();
                    ShockwaveStarted?.Invoke(this);
                }
            }
            else if (_stage == Stage.Shockwave)
            {
                _shockwaveElapsed += dt;
                if (_shockwaveElapsed >= ShockwaveDuration)
                {
                    _stage = Stage.Freezing;
                    _freezeElapsed = 0f;
                    FreezeSnowballs();
                    ShockwaveEnded?.Invoke(this);
                }
            }
            else if (_stage == Stage.Freezing)
            {
                _freezeElapsed += dt;
                if (_freezeElapsed >= FreezeDuration)
                {
                    _stage = Stage.Recovering;
                    _recoveryElapsed = 0f;
                    ReleaseSnowballs();
                    Released?.Invoke(this);
                }
            }
            else if (_stage == Stage.Recovering)
            {
                _recoveryElapsed += dt;
                if (_recoveryElapsed >= RecoveryDuration)
                {
                    Complete();
                }
            }
        }

        /// <summary>从施法者身边爆开冰蓝冲击波；冲击波结束后才冻结全部雪球。</summary>
        private void SpawnShockwave()
        {
            var parent = _caster.GetParent();
            if (parent == null)
            {
                parent = GetTree().CurrentScene;
            }

            if (parent == null)
            {
                parent = GetTree().Root;
            }

            var origin = _caster.GlobalPosition + Vector3.Up * 1.0f;
            // 冲击波对范围内角色施加无伤害击飞；不再造成生命值扣减。
            ApplyShockwaveKnockback();

            // 参考视频：巨大白蓝爆炸球 + 向外扩张的冲击波环。
            var shockScene = GD.Load<PackedScene>("res://scenes/vfx/snowEffect/snowShockwave.tscn");
            if (shockScene != null)
            {
                var shock = shockScene.Instantiate<Node3D>();
                SetPortraitExcludedLayer(shock);
                parent.AddChild(shock);
                shock.GlobalPosition = origin;
                shock.Scale = Vector3.One * 1.1f;

                var ringTween = parent.CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
                ringTween.TweenProperty(shock, "scale", Vector3.One * 18f, ShockwaveDuration - 0.03f);
            }

            var blastShader = GD.Load<Shader>("res://gameAsset/shaders/perfectFreezeBlastSphere.gdshader");
            if (blastShader == null)
            {
                return;
            }

            var blastMaterial = new ShaderMaterial { Shader = blastShader };
            blastMaterial.SetShaderParameter("band_color", new Color(0.78f, 0.93f, 1f));
            blastMaterial.SetShaderParameter("outline_color", new Color(0.55f, 0.82f, 1f));
            blastMaterial.SetShaderParameter("core_color", Colors.White);
            blastMaterial.SetShaderParameter("fade", 1f);
            blastMaterial.SetShaderParameter("bubble_scale", 8f);

            var blast = new MeshInstance3D
            {
                Name = "PerfectFreezeShockwaveBlast",
                Mesh = new SphereMesh
                {
                    Radius = 1f,
                    Height = 2f,
                    RadialSegments = 32,
                    Rings = 16,
                    Material = blastMaterial,
                },
                Scale = Vector3.One * 0.35f,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            };
            SetPortraitExcludedLayer(blast);
            parent.AddChild(blast);
            blast.GlobalPosition = origin;

            var blastTween = parent.CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            blastTween.TweenProperty(blast, "scale", Vector3.One * 11f, 0.26f);
            blastTween.TweenInterval(0.03f);
            blastTween.TweenProperty(blastMaterial, "shader_parameter/fade", 0f, 0.16f)
                .SetEase(Tween.EaseType.InOut);
            blastTween.TweenCallback(Callable.From(() =>
            {
                if (IsInstanceValid(blast))
                {
                    blast.QueueFree();
                }
            }));
        }

        /// <summary>
        /// 冲击波击飞：只施加击飞冲量，不扣血、不产生伤害数字；越靠近施法者击飞越强。
        /// </summary>
        private void ApplyShockwaveKnockback()
        {
            if (_caster == null || !IsInstanceValid(_caster))
            {
                return;
            }

            var origin = _caster.GlobalPosition;
            var center = origin + Vector3.Up * 1.0f;
            var affected = new HashSet<ulong>();
            foreach (var group in ShockwaveTargetGroups)
            {
                foreach (var node in GetTree().GetNodesInGroup(group))
                {
                    if (node is not PlayerController target || target == _caster
                        || target.IsDead || target.IsInvulnerable
                        || !affected.Add(target.GetInstanceId()))
                    {
                        continue;
                    }

                    var targetCenter = target.GlobalPosition + Vector3.Up * 0.75f;
                    var distance = targetCenter.DistanceTo(center);
                    if (distance > ShockwaveRadius)
                    {
                        continue;
                    }

                    var ratio = Mathf.Clamp(distance / ShockwaveRadius, 0f, 1f);
                    var force = Mathf.Lerp(ShockwaveKnockbackMax, ShockwaveKnockbackMin, ratio);
                    // 伤害传 0：沿用击飞/受击硬直流程，但不会扣血，也不会生成伤害数字。
                    target.TakeDamage(0f, origin, force, true, 2.6f);
                }
            }
        }

        /// <summary>将冲击波特效放到头像摄像机排除的渲染层。</summary>
        private static void SetPortraitExcludedLayer(Node node)
        {
            if (node is VisualInstance3D visual)
            {
                visual.Layers = PortraitExcludedVfxLayer;
            }

            foreach (var child in node.GetChildren())
            {
                SetPortraitExcludedLayer(child);
            }
        }

        private void SpawnSnowball()
        {
            var ball = _snowballScene.Instantiate<PerfectFreezeSnowball>();
            var parent = _caster.GetParent();
            if (parent == null)
            {
                parent = GetTree().CurrentScene;
            }

            if (parent == null)
            {
                parent = GetTree().Root;
            }

            parent.AddChild(ball);

            var origin = _caster.GlobalPosition + Vector3.Up * SpawnHeight;
            origin += new Vector3(
                _rng.RandfRange(-0.18f, 0.18f),
                _rng.RandfRange(-0.12f, 0.12f),
                _rng.RandfRange(-0.18f, 0.18f));
            ball.GlobalPosition = origin;
            ball.Shooter = _caster;
            ball.Setup(Palette[_rng.RandiRange(0, Palette.Length - 1)], _rng.RandfRange(0.78f, 1.25f), _damage);

            var yaw = _rng.RandfRange(0f, Mathf.Tau);
            var pitch = Mathf.Lerp(-0.35f, 1.12f, _rng.Randf());
            var direction = new Vector3(
                Mathf.Sin(yaw) * Mathf.Cos(pitch),
                Mathf.Sin(pitch),
                Mathf.Cos(yaw) * Mathf.Cos(pitch));
            var speed = Mathf.Lerp(8.5f, 13.5f, _rng.Randf()) * _speedBonus;
            ball.Launch(direction * speed);
            _snowballs.Add(ball);
        }

        private void FreezeSnowballs()
        {
            foreach (var ball in _snowballs)
            {
                if (ball != null && IsInstanceValid(ball) && ball.IsActive)
                {
                    ball.Freeze();
                }
            }
        }

        private void ReleaseSnowballs()
        {
            foreach (var ball in _snowballs)
            {
                if (ball != null && IsInstanceValid(ball) && ball.IsActive)
                {
                    var direction = RandomReleaseDirection();
                    var targetSpeed = _rng.RandfRange(6.0f, 10.0f) * _speedBonus;
                    var rampTime = _rng.RandfRange(0.5f, 0.85f);
                    ball.Release(direction, targetSpeed / Mathf.Max(rampTime, 0.05f), targetSpeed);
                }
            }
        }

        /// <summary>在单位球面上取均匀的随机释放方向。</summary>
        private Vector3 RandomReleaseDirection()
        {
            var vertical = _rng.RandfRange(-1f, 1f);
            var horizontal = Mathf.Sqrt(Mathf.Max(0f, 1f - vertical * vertical));
            var yaw = _rng.RandfRange(0f, Mathf.Tau);
            return new Vector3(
                Mathf.Cos(yaw) * horizontal,
                vertical,
                Mathf.Sin(yaw) * horizontal);
        }

        private void Complete()
        {
            if (_finished)
            {
                return;
            }

            _finished = true;
            _stage = Stage.Finished;
            Finished?.Invoke(this);
            QueueFree();
        }

        /// <summary>
        /// 施法者被打断/移除后，把已经进入冲击波阶段的特效从施法者节点上解绑，
        /// 让它继续执行冻结、释放和清理，不再依赖施法者。
        /// </summary>
        public void DetachFromCaster()
        {
            if (_finished || _detached || !HasShockwaveStarted)
            {
                return;
            }

            _detached = true;
            _caster = null;
            var oldParent = GetParent();
            var worldParent = oldParent?.GetParent();
            if (worldParent == null && IsInsideTree())
            {
                worldParent = GetTree().CurrentScene ?? GetTree().Root;
            }

            if (worldParent != null && worldParent.IsInsideTree() && worldParent != oldParent)
            {
                Reparent(worldParent, true);
            }
        }

        public void Cancel(bool clearProjectiles = false)
        {
            if (_finished)
            {
                return;
            }

            if (clearProjectiles)
            {
                foreach (var ball in _snowballs)
                {
                    if (ball != null && IsInstanceValid(ball))
                    {
                        ball.Destroy(true);
                    }
                }
            }
            else
            {
                ReleaseSnowballs();
            }

            _snowballs.Clear();
            _finished = true;
            _stage = Stage.Finished;
            Finished?.Invoke(this);
            QueueFree();
        }

        public override void _ExitTree()
        {
            if (_finished)
            {
                return;
            }

            foreach (var ball in _snowballs)
            {
                if (ball != null && IsInstanceValid(ball))
                {
                    ball.Destroy(true);
                }
            }

            _snowballs.Clear();
        }
    }
}
