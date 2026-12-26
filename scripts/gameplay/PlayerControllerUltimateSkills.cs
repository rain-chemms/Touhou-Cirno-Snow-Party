using System.Collections.Generic;
using CirnoSnowParty.Core;
using Godot;

namespace CirnoSnowParty.Gameplay
{
    public partial class PlayerController
    {
        private const float UltraIceSpikesDuration = 2.25f;
        private const float UltraIceSpikesTickInterval = 0.32f;
        private const float UltraIceSpikesBaseLength = 6.0f;
        private const float UltraIceSpikesBaseGrowSpeed = 5.5f;
        private const float UltraIceSpikesBaseWidth = 1.35f;
        private const float UltraIceSpikesBaseHeight = 2.0f;
        private const float UltraChargeBaseDamage = 4f;
        private const float UltraChargeBaseSpeed = 30f;
        private const float SnowColumnProjectileBaseScale = 2f;

        // 骑士踢俯冲视觉：按当前踢向的下俯角度给整个人物做俯仰倾斜。
        private const float KnightKickBodyTiltPerDescent = 0.85f;
        private const float KnightKickBodyTiltMin = -25f;
        private const float KnightKickBodyTiltMax = 50f;

        // 冷冻冰雾旋转阶段：深蓝球体随视觉半径逐步扩大，持续造成无击退伤害。
        private const float FreezingMistAuraTickInterval = 0.18f;
        private const float FreezingMistAuraTickDamage = 3f;

        // 剑状制雪机：旋转 → 搭姿势蓄势 → 刺出。所有阶段改用时间插值，避免剑的朝向瞬间跳变。
        private const float SwordMachineSpinDuration = 0.82f;
        private const float SwordMachineWindupDuration = 0.18f;
        private const float SwordMachineThrustDuration = 0.26f;
        private const float SwordMachineThrustStrikeTime = 0.08f;
        private const float SwordMachineThrustBaseDistance = 2.4f;
        // 突刺判定：前方扇形 + 覆盖角色两侧（仅前半区，不含身后）的胶囊形。
        private const float SwordMachineThrustConeRange = 4.4f;
        private const float SwordMachineThrustConeDot = 0.22f;
        private const float SwordMachineThrustCapsuleLength = 2.8f;
        private const float SwordMachineThrustSideRadius = 2.4f;
        private const float SwordBladeTipLocalZ = 0.75f + 1.17f * 1.1f;

        // 冷冻光束：3 道扇形水平射线柱；命中敌人或穿过静态场景时每条射线独立缩短，Lv4 留下完美冻结雪球尾迹。
        private const float FreezingBeamWindupDuration = 0.26f;
        private const float FreezingBeamRecoveryDuration = 0.42f;
        private const float FreezingBeamBaseLength = 5.0f;
        private const float FreezingBeamSpeed = 18.0f;
        private const float FreezingBeamMaxTravel = 18.0f;
        private const float FreezingBeamBaseDamage = 10.0f;
        private const float FreezingBeamDamageInterval = 0.15f;
        private const float FreezingBeamLengthLossPerHit = 0.75f;
        private const float FreezingBeamBaseHitRadius = 0.27f;
        private const float FreezingBeamFanHalfAngleDegrees = 10f;
        private const float FreezingBeamMuzzleOffset = 0.35f;
        private const float FreezingBeamHeight = 1.05f;

        private float _ultimatePulseTimer;
        private float _curlingStoneTrimTimer;
        private Node3D? _freezingMistAura;
        private Tween? _freezingMistAuraTween;
        private float _freezingMistAuraTickTimer;
        private bool _freezingMistBurstResolved;
        private bool _swordMachineStrikeResolved;
        private SwordSpinVortexVfx? _swordSpinVfx;
        private Hitbox? _freezingBeamLockHitbox;
        private Vector3 _freezingBeamAimPoint;
        private bool _freezingBeamAimLocked;

        private bool _iceSpikeFieldActive;
        private float _iceSpikeFieldTime;
        private float _iceSpikeFieldTick;
        private float _iceSpikeFieldGrowSpeed;
        private float _iceSpikeFieldLength;
        private float _iceSpikeFieldWidth;
        private float _iceSpikeFieldHeight;
        private float _iceSpikeFieldDamage;
        private Vector3 _iceSpikeFieldOrigin;
        private Vector3 _iceSpikeFieldDir = Vector3.Back;
        private Vector3 _iceSpikeFieldRight = Vector3.Right;
        private Area3D? _iceSpikeHitbox;
        private BoxShape3D? _iceSpikeHitboxShape;
        private readonly HashSet<ulong> _iceSpikeOverlapIds = new();

        // ---------------------------------------------------------------- 冷冻冰雾

        private void StartFreezingMist()
        {
            _ultimateTime = 0f;
            _ultimatePhase = 0;
            _ultimatePulseTimer = 0f;
            _ultimateShotsTimer = 0f;
            _freezingMistBurstResolved = false;
            _freezingMistAuraTickTimer = FreezingMistAuraTickInterval;
            PlayClipForce("Charge");
            StartFreezingMistAura();
        }

        private void UpdateFreezingMist(float dt)
        {
            // 真人按住 Q 时维持一阶段，松开立即进入二阶段；训练 Bot/自动冒烟没有按键，
            // 沿用原本的 0.72/0.95 秒维持时长，避免无限施法。
            if (!IsFreezingMistHoldActive())
            {
                FinishFreezingMistBurst();
                return;
            }

            _ultimateTime += dt;
            var growDuration = _ultimatePowerLevel >= 1 ? 0.72f : 0.95f;
            _ultimateSpinAccum += Mathf.Tau * 2.25f / Mathf.Max(growDuration, 0.01f) * dt;
            Rotation = new Vector3(0f, _ultimateSpinBaseYaw + _ultimateSpinAccum, 0f);
            Velocity = Vector3.Zero;
            if (_freezingMistAura != null && IsInstanceValid(_freezingMistAura))
            {
                _freezingMistAura.Rotation = new Vector3(0f, _ultimateSpinAccum * 1.6f, 0f);
            }

            // 按住期间持续消耗灵力。期间暂停自然回灵（由 PlayerController 主循环跳过），
            // 因此界面显示的“灵力值/s”就是实际净消耗速度。灵力耗尽自动释放二阶段。
            var drainPerSecond = UltimateCatalog.Get("freezingMist")?.ManaDrainPerSecond ?? 0f;
            if (drainPerSecond > 0f)
            {
                Mana = Mathf.Max(0f, Mana - drainPerSecond * dt);
                if (Mana <= 0f)
                {
                    FinishFreezingMistBurst();
                    return;
                }
            }

            // 一阶段深蓝球体：按当前增长到的球体半径结算持续伤害，不施加击退。
            _freezingMistAuraTickTimer -= dt;
            if (_freezingMistAuraTickTimer <= 0f)
            {
                _freezingMistAuraTickTimer += FreezingMistAuraTickInterval;
                var finalRadius = _ultimatePowerLevel >= 3 ? 4.8f : 3.2f;
                ApplyFreezingMistAuraTick(GetCurrentFreezingMistRadius(finalRadius));
            }

            // 长按期间持续维持动作锁，避免普通攻击/其他操作与一阶段重叠。
            _attackLock = Mathf.Max(_attackLock, 0.2f);
        }

        private bool IsFreezingMistHoldActive()
        {
            if (!IsControllable || _botActive || _ultimateSmokeMode)
            {
                var holdDuration = _ultimatePowerLevel >= 1 ? 0.72f : 0.95f;
                return _ultimateTime < holdDuration;
            }

            var actionId = _ultimateSlotIndex == 0 ? "skill1" : "skill2";
            return Input.IsActionPressed(actionId);
        }

        private float GetCurrentFreezingMistRadius(float finalRadius)
        {
            if (_freezingMistAura != null && IsInstanceValid(_freezingMistAura))
            {
                return Mathf.Clamp(_freezingMistAura.Scale.X, 0.05f, finalRadius);
            }

            // 极端情况下特效未创建时，按与视觉 tween 相同的 CubicOut 曲线计算成长半径。
            var duration = _ultimatePowerLevel >= 1 ? 0.72f : 0.95f;
            var ratio = Mathf.Clamp(_ultimateTime / Mathf.Max(duration, 0.01f), 0f, 1f);
            var eased = 1f - Mathf.Pow(1f - ratio, 3f);
            return Mathf.Lerp(finalRadius * 0.2f, finalRadius, eased);
        }

        /// <summary>
        /// 深蓝球体的持续伤害：只按当前球体半径命中，不改变目标速度，因此没有击退。
        /// </summary>
        private void ApplyFreezingMistAuraTick(float radius)
        {
            var center = GlobalPosition + Vector3.Up * 1.0f;
            var hits = 0;

            foreach (var target in GetUltimateEnemyPlayers(center, radius))
            {
                if (target == null || target.IsDead || target.IsInvulnerable)
                {
                    continue;
                }

                var healthBefore = target.Health;
                // heavy=false、knockbackForce=0：只扣血与普通受击反馈，不发射任何击飞速度。
                target.TakeDamage(FreezingMistAuraTickDamage, center, 0f, false);
                var applied = Mathf.Max(0f, healthBefore - target.Health);
                if (applied > 0f)
                {
                    AddPowerFromDamage(applied);
                    hits++;
                }
            }

            foreach (var dummy in GetUltimateDummies(center, radius))
            {
                if (dummy == null || dummy.IsDead)
                {
                    continue;
                }

                dummy.TakeDamage(FreezingMistAuraTickDamage);
                AddPowerFromDamage(FreezingMistAuraTickDamage);
                hits++;
            }

            LogUltimateSmoke($"freezingMistAuraTick radius={radius:0.00} hits={hits} damage={FreezingMistAuraTickDamage}");
        }

        private void FinishFreezingMistBurst()
        {
            if (_freezingMistBurstResolved)
            {
                return;
            }

            // 二阶段浅色球体爆散：瞬间伤害并施加击飞；一阶段的持续伤害由 ApplyFreezingMistAuraTick 单独结算。
            _freezingMistBurstResolved = true;
            var radius = _ultimatePowerLevel >= 3 ? 4.8f : 3.2f;
            var center = GlobalPosition + Vector3.Up * 1.0f;
            var damage = 30f;
            var horizontal = _ultimatePowerLevel >= 4 ? 10.5f : 7.5f;
            var upward = _ultimatePowerLevel >= 4 ? 8.0f : 6.2f;
            LogUltimateSmoke($"freezingMistBurst radius={radius} power={_ultimatePowerLevel}");

            foreach (var target in GetUltimateEnemyPlayers(center, radius))
            {
                var direction = target.GlobalPosition - GlobalPosition;
                direction.Y = 0f;
                if (direction.LengthSquared() < 0.001f)
                {
                    direction = Vector3.Back;
                }

                DamageUltimatePlayer(target, damage, direction.Normalized(), horizontal, upward, 1.7f);
            }

            foreach (var dummy in GetUltimateDummies(center, radius))
            {
                DamageUltimateDummy(dummy, damage);
            }

            if (_ultimatePowerLevel >= 2)
            {
                LogUltimateSmoke("freezingMistRadialShots count=10");
                for (var i = 0; i < 10; i++)
                {
                    var angle = i * Mathf.Tau / 10f + RandUltimateRange(-0.12f, 0.12f);
                    var dir = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                    var projectileScene = GD.Load<PackedScene>(
                        i % 2 == 0 ? "res://scenes/bullets/snowball.tscn" : "res://scenes/bullets/snowKunai.tscn");
                    if (projectileScene == null)
                    {
                        continue;
                    }

                    if (projectileScene.Instantiate() is not Snowball projectile)
                    {
                        continue;
                    }

                    projectile.Shooter = this;
                    projectile.IgnoreAllies = true;
                    projectile.Damage = 6f;
                    projectile.Lifetime = 1.8f;
                    projectile.StraightDistance = 2.4f;
                    projectile.Gravity = 10f;
                    projectile.Velocity = (dir + Vector3.Up * 0.08f).Normalized() * 11.5f;
                    GetParent().AddChild(projectile);
                    projectile.GlobalPosition = GlobalPosition + Vector3.Up * 1.05f + dir * 0.75f;
                }
            }

            SpawnUltimateVfx("res://scenes/vfx/character/freezingMistBurst.tscn", center, radius);
            FinishUltimateSkill();
        }

        private void StartFreezingMistAura()
        {
            var scene = GD.Load<PackedScene>("res://scenes/vfx/character/freezingMistAura.tscn");
            if (scene == null)
            {
                return;
            }

            _freezingMistAuraTween?.Kill();
            if (_freezingMistAura != null && IsInstanceValid(_freezingMistAura))
            {
                _freezingMistAura.QueueFree();
            }

            var aura = scene.Instantiate<Node3D>();
            aura.Name = "FreezingMistAura";
            AddChild(aura);
            aura.Position = new Vector3(0f, 1.0f, 0f);
            var radius = _ultimatePowerLevel >= 3 ? 4.8f : 3.2f;
            var finalScale = radius;
            aura.Scale = Vector3.One * (finalScale * 0.2f);
            _freezingMistAura = aura;

            var duration = _ultimatePowerLevel >= 1 ? 0.72f : 0.95f;
            _freezingMistAuraTween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            _freezingMistAuraTween.TweenProperty(aura, "scale", Vector3.One * finalScale, duration);
        }

        private void StopFreezingMistAura()
        {
            _freezingMistAuraTween?.Kill();
            _freezingMistAuraTween = null;
            var aura = _freezingMistAura;
            _freezingMistAura = null;
            if (aura == null || !IsInstanceValid(aura))
            {
                return;
            }

            var tween = CreateTween().SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);
            tween.TweenProperty(aura, "scale", Vector3.One * 0.02f, 0.18f);
            tween.TweenCallback(Callable.From(() =>
            {
                if (IsInstanceValid(aura))
                {
                    aura.QueueFree();
                }
            }));
        }

        // ---------------------------------------------------------------- 剑状制雪机

        private void StartSwordSnowMachine()
        {
            _ultimateTime = 0f;
            _ultimatePhase = 0;
            _ultimatePulseTimer = 0f;
            _ultimateShotsTimer = 0f;
            _swordMachineStrikeResolved = false;

            _ultimateDir = GetUltimateMoveDirection();
            _ultimateYawRestore = Mathf.Atan2(_ultimateDir.X, _ultimateDir.Z);
            _ultimateFinalYaw = _ultimateYawRestore;

            CancelActiveBasicSwordSwing();
            PlayClipForce("MeleeAttack", 0.16f);
            ShowSwordIdle();
            _swinging = true;
            if (_swordPivot != null)
            {
                _swordPivot.Visible = true;
            }

            SpawnUltimateVfx("res://scenes/vfx/snowEffect/snowShockwave.tscn", GlobalPosition + Vector3.Up * 0.8f, 0.9f);
            StartSwordSpinVfx(GetSwordMachineSpinRadius(_ultimatePowerLevel));
            PlayUltimateSfx(
                GD.Randf() < 0.5f
                    ? "res://gameAsset/audios/sfx/weapon/snowSword/snowSword_dash_1.ogg"
                    : "res://gameAsset/audios/sfx/weapon/snowSword/snowSword_dash_2.ogg",
                0f,
                8f,
                38f);
        }

        private static float GetSwordMachineSpinRadius(int level)
        {
            return level >= 3 ? 3.3f : 2.2f;
        }

        private void StartSwordSpinVfx(float radius)
        {
            StopSwordSpinVfx();
            var scene = GD.Load<PackedScene>("res://scenes/vfx/weapon/snowSwordSpinVortex.tscn");
            if (scene == null || scene.Instantiate() is not SwordSpinVortexVfx vortex)
            {
                return;
            }

            vortex.OuterRadius = radius;
            vortex.Position = new Vector3(0f, 0.95f, 0f);
            AddChild(vortex);
            _swordSpinVfx = vortex;
        }

        private void StopSwordSpinVfx()
        {
            if (_swordSpinVfx != null && IsInstanceValid(_swordSpinVfx))
            {
                _swordSpinVfx.Stop();
            }

            _swordSpinVfx = null;
        }

        private void UpdateSwordSnowMachine(float dt)
        {
            var level = _ultimatePowerLevel;
            _ultimateTime += dt;

            if (_ultimatePhase == 0)
            {
                var speedMultiplier = level >= 2 ? 1.5f : 1f;
                _ultimateSpinAccum += dt * Mathf.DegToRad(760f * speedMultiplier);
                Rotation = new Vector3(0f, _ultimateSpinBaseYaw + _ultimateSpinAccum, 0f);

                var dashDistance = 4.5f * (level >= 1 ? 1.5f : 1f);
                var dashSpeed = dashDistance / SwordMachineSpinDuration;
                Velocity = new Vector3(_ultimateDir.X * dashSpeed, Velocity.Y, _ultimateDir.Z * dashSpeed);
                UpdateSwordSnowMachineRig(dt, new Vector3(0f, 1.02f, 0.04f), -8f, 88f, 10f);

                _ultimatePulseTimer -= dt;
                if (_ultimatePulseTimer <= 0f)
                {
                    _ultimatePulseTimer = 0.22f;
                    var spinRadius = GetSwordMachineSpinRadius(level);
                    var damage = 8f;
                    foreach (var target in GetUltimateEnemyPlayers(GlobalPosition + Vector3.Up * 0.85f, spinRadius))
                    {
                        var push = target.GlobalPosition - GlobalPosition;
                        push.Y = 0f;
                        DamageUltimatePlayerLight(target, damage, push);
                    }

                    foreach (var dummy in GetUltimateDummies(GlobalPosition + Vector3.Up * 0.85f, spinRadius))
                    {
                        DamageUltimateDummy(dummy, damage);
                    }
                }

                _ultimateShotsTimer -= dt;
                if (_ultimateShotsTimer <= 0f)
                {
                    _ultimateShotsTimer = 0.115f;
                    if (level >= 4)
                    {
                        SpawnSwordSnowCone();
                    }
                }

                if (_ultimateTime >= SwordMachineSpinDuration)
                {
                    _ultimatePhase = 1;
                    _ultimateTime = 0f;
                    _ultimatePulseTimer = 0f;
                    StopSwordSpinVfx();
                    PlaySwordSnowMachineWindup();
                }

                return;
            }

            if (_ultimatePhase == 1)
            {
                // 搭姿势前摇：停住冲刺，身体转向最终刺出方向，剑收回蓄势。
                var damping = Mathf.Exp(-dt * 16f);
                Velocity = new Vector3(Velocity.X * damping, Velocity.Y, Velocity.Z * damping);
                var windupTurn = 1f - Mathf.Exp(-dt * 22f);
                Rotation = new Vector3(0f, Mathf.LerpAngle(Rotation.Y, _ultimateFinalYaw, windupTurn), 0f);
                UpdateSwordSnowMachineRig(dt, new Vector3(0f, 1.05f, -0.22f), 16f, 148f, 14f);

                if (_ultimateTime >= SwordMachineWindupDuration)
                {
                    _ultimatePhase = 2;
                    _ultimateTime = 0f;
                    _ultimatePulseTimer = 0f;
                    _swordMachineStrikeResolved = false;
                    PlayUltimateSfx("res://gameAsset/audios/sfx/weapon/snowSword/snowSword_slash_1.ogg", 0f, 8f, 38f);
                }

                return;
            }

            if (_ultimatePhase == 2)
            {
                var thrustDistance = SwordMachineThrustBaseDistance;
                var thrustSpeed = thrustDistance / SwordMachineThrustDuration;
                Velocity = new Vector3(_ultimateDir.X * thrustSpeed, Velocity.Y, _ultimateDir.Z * thrustSpeed);
                var thrustTurn = 1f - Mathf.Exp(-dt * 30f);
                Rotation = new Vector3(0f, Mathf.LerpAngle(Rotation.Y, _ultimateFinalYaw, thrustTurn), 0f);
                UpdateSwordSnowMachineRig(dt, new Vector3(0f, 1.02f, 0.32f), -2f, 0f, 34f);

                if (!_swordMachineStrikeResolved && _ultimateTime >= SwordMachineThrustStrikeTime)
                {
                    _swordMachineStrikeResolved = true;
                    ApplySwordThrust(level);
                    // 最后突刺使用新做的扁气刃贴图表现，区别于旋转阶段的月牙刀身。
                    SpawnSwordThrustAirBladeVfx();
                    SpawnUltimateVfx(
                        "res://scenes/vfx/snowEffect/snowImpactStar.tscn",
                        GetSwordTipPosition(),
                        1.5f,
                        _ultimateFinalYaw);
                    PlayUltimateSfx("res://gameAsset/audios/sfx/weapon/snowSword/snowSword_hit.ogg", 2f, 9f, 42f);
                }

                if (_ultimateTime >= SwordMachineThrustDuration)
                {
                    FinishUltimateSkill();
                }
            }
        }

        /// <summary>
        /// 前摇开始时从头播放一份 MeleeAttack 副本，并与旋转阶段的同一动画交叉淡入。
        /// 副本会一直播放到刺出阶段，避免刺出时重播动画造成手臂和剑的姿态硬切。
        /// </summary>
        private void PlaySwordSnowMachineWindup()
        {
            if (_anims == null || !IsInstanceValid(_anims) || !_anims.HasAnimation("MeleeAttack"))
            {
                PlayClipForce("Charge", 0.18f);
                return;
            }

            var clip = EnsureFullClip("MeleeAttack", "swordMachineWindup");
            _currentClip = "MeleeAttack";

            // 让 MeleeAttack 原有挥击帧落在本次冰剑刺出的命中时刻：
            // 普通近战命中在 0.10 + LungeTime * 0.75 秒，本技能命中在 前摇 + 刺出判定 的合计时刻。
            var basicSpeed = _meleeAnimLength / Mathf.Max(AttackLockTime, 0.05f);
            var basicHitTime = 0.10f + LungeTime * 0.75f;
            var windupHitTime = SwordMachineWindupDuration + SwordMachineThrustStrikeTime;
            _anims.SpeedScale = Mathf.Max(0.2f, basicSpeed * basicHitTime / Mathf.Max(windupHitTime, 0.05f));
            _anims.Play(clip, 0.16f);
        }

        /// <summary>把雪剑枢轴平滑推进到目标姿态；指数插值天然带缓入缓出，快速刺出也不会瞬移。</summary>
        private void UpdateSwordSnowMachineRig(float dt, Vector3 targetPosition, float pitchDegrees, float yawDegrees, float speed)
        {
            if (_swordPivot == null || !IsInstanceValid(_swordPivot))
            {
                return;
            }

            var blend = 1f - Mathf.Exp(-speed * Mathf.Max(dt, 0.0001f));
            _swordPivot.Position = _swordPivot.Position.Lerp(targetPosition, blend);
            var rotation = _swordPivot.Rotation;
            _swordPivot.Rotation = new Vector3(
                Mathf.LerpAngle(rotation.X, Mathf.DegToRad(pitchDegrees), blend),
                Mathf.LerpAngle(rotation.Y, Mathf.DegToRad(yawDegrees), blend),
                Mathf.LerpAngle(rotation.Z, 0f, blend));
        }

        private Vector3 GetSwordTipPosition()
        {
            if (_swordPivot == null || !IsInstanceValid(_swordPivot))
            {
                return GlobalPosition + Vector3.Up * 1.0f + _ultimateDir * 2.2f;
            }

            return _swordPivot.ToGlobal(new Vector3(0f, 0f, SwordBladeTipLocalZ));
        }

        private void ApplySwordThrust(int level)
        {
            // 判定仅保留实际突刺方向的前方与两侧：胶囊形前段总长 2.8 + 2.4 = 5.2 米，身后半区会被过滤。
            var range = Mathf.Max(SwordMachineThrustConeRange, SwordMachineThrustCapsuleLength + SwordMachineThrustSideRadius);
            var damage = 24f;
            var horizontal = 8f;
            var upward = 6.4f;
            LogUltimateSmoke($"swordThrust range={range} cone={SwordMachineThrustConeRange} side={SwordMachineThrustSideRadius} power={level}");

            foreach (var target in GetUltimateEnemyPlayers(GlobalPosition + Vector3.Up * 0.85f, range))
            {
                if (!IsInsideSwordThrustHitArea(target.GlobalPosition))
                {
                    continue;
                }

                var toTarget = target.GlobalPosition - GlobalPosition;
                toTarget.Y = 0f;
                if (toTarget.LengthSquared() < 0.001f)
                {
                    toTarget = _ultimateDir;
                }

                DamageUltimatePlayer(target, damage, toTarget.Normalized(), horizontal, upward, 1.7f);
            }

            foreach (var dummy in GetUltimateDummies(GlobalPosition + Vector3.Up * 0.85f, range))
            {
                if (!IsInsideSwordThrustHitArea(dummy.GlobalPosition))
                {
                    continue;
                }

                DamageUltimateDummy(dummy, damage);
            }
        }

        /// <summary>
        /// 突刺范围 = 前方大扇形 ∪ 角色两侧的前半胶囊形。
        /// 扇形保留原有朝向过滤并扩大距离；半胶囊让角色左右也能命中，但不覆盖身后。
        /// </summary>
        private bool IsInsideSwordThrustHitArea(Vector3 targetPosition)
        {
            var offset = targetPosition - GlobalPosition;
            offset.Y = 0f;
            // 必须沿本次实际突刺方向判断前后，不能用世界 Z 轴（否则向上/斜后方刺出会漏判）。
            if (offset.Dot(_ultimateDir) < 0f)
            {
                return false;
            }

            var flatDistanceSquared = offset.LengthSquared();
            if (flatDistanceSquared < 0.001f)
            {
                return true;
            }

            var flatDistance = Mathf.Sqrt(flatDistanceSquared);
            if (flatDistance <= SwordMachineThrustConeRange
                && offset.Normalized().Dot(_ultimateDir) >= SwordMachineThrustConeDot)
            {
                return true;
            }

            var along = Mathf.Clamp(offset.Dot(_ultimateDir), 0f, SwordMachineThrustCapsuleLength);
            var closest = _ultimateDir * along;
            return (offset - closest).LengthSquared() <= SwordMachineThrustSideRadius * SwordMachineThrustSideRadius;
        }

        /// <summary>最后突刺使用的扁气刃：新贴图 + 新 shader，仅覆盖刺出方向。</summary>
        private void SpawnSwordThrustAirBladeVfx()
        {
            SpawnUltimateVfx(
                "res://scenes/vfx/weapon/snowSwordThrustAirBlade.tscn",
                GlobalPosition + Vector3.Up * 1.1f,
                1f,
                _ultimateFinalYaw);
        }

        private void SpawnSwordSnowCone()
        {
            var scene = GD.Load<PackedScene>("res://scenes/bullets/snowKunai.tscn");
            if (scene == null || scene.Instantiate() is not Snowball projectile)
            {
                return;
            }

            var angle = _ultimateSpinAccum + RandUltimateRange(-0.4f, 0.4f);
            var dir = new Vector3(Mathf.Sin(angle), RandUltimateRange(0.2f, 0.7f), Mathf.Cos(angle)).Normalized();
            projectile.Shooter = this;
            projectile.IgnoreAllies = true;
            projectile.Damage = 6f;
            projectile.Lifetime = 1.6f;
            projectile.StraightDistance = 1.5f;
            projectile.Gravity = 12f;
            projectile.Velocity = dir * RandUltimateRange(10f, 16f);
            GetParent().AddChild(projectile);
            projectile.GlobalPosition = GlobalPosition + Vector3.Up * 1.1f + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 0.5f;
            LogUltimateSmoke("swordSnowCone spawned");
        }

        private void DamageUltimatePlayerLight(PlayerController target, float damage, Vector3 pushDirection)
        {
            if (target == null || !IsInstanceValid(target) || target.IsInvulnerable || target.IsKnockdownInvulnerable)
            {
                return;
            }

            target.TakeDamage(damage, GlobalPosition, 1.2f);
            if (damage > 0f)
            {
                AddPowerFromDamage(damage);
            }
        }

        private void StopSwordMachinePose()
        {
            _swinging = false;
            _swordIdleT = 0f;
            _swordPoseInit = false;
            if (_swordPivot != null && IsInstanceValid(_swordPivot))
            {
                // 结束时让剑从刺出姿态平滑回到持剑待机位，同时由 SheatheSword 做缩放淡出。
                var tween = CreateTween().SetParallel(true).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
                tween.TweenProperty(_swordPivot, "rotation", new Vector3(0f, Mathf.DegToRad(-138f), 0f), 0.14f);
                tween.TweenProperty(_swordPivot, "position", _swordHomePos, 0.14f);
            }

            SheatheSword(force: true);
        }

        // ---------------------------------------------------------------- 寒冰地刺

        private void StartIceSpikes()
        {
            _ultimateTime = 0f;
            _ultimatePhase = 0;
            _ultimatePulseTimer = 0f;
            _ultimateDir = new Vector3(Mathf.Sin(Rotation.Y), 0f, Mathf.Cos(Rotation.Y)).Normalized();
            if (_ultimateSmokeMode && IsControllable)
            {
                var smokeDir = GetUltimateSmokeTargetPoint() - GlobalPosition;
                smokeDir.Y = 0f;
                if (smokeDir.LengthSquared() > 0.001f)
                {
                    _ultimateDir = smokeDir.Normalized();
                }
            }

            _ultimateYawRestore = Rotation.Y;
            PlayAttackAnim("MeleeAttack", _meleeAnimLength);
            PlayUltimateSfx("res://gameAsset/audios/sfx/weapon/frostRay/frostRay_beam.ogg", -2f, 7f, 32f);
        }

        private void UpdateIceSpikes(float dt)
        {
            _ultimateTime += dt;
            if (_ultimatePhase == 0)
            {
                if (_ultimateTime >= 0.28f)
                {
                    SpawnIceSpikeField();
                    FinishUltimateSkill();
                }
            }
        }

        private void SpawnIceSpikeField()
        {
            var level = _ultimatePowerLevel;
            _iceSpikeFieldActive = true;
            _iceSpikeFieldTime = 0f;
            _iceSpikeFieldTick = 0.22f;
            _iceSpikeFieldGrowSpeed = UltraIceSpikesBaseGrowSpeed * (level >= 3 ? 1.75f : 1f);
            _iceSpikeFieldLength = UltraIceSpikesBaseLength * (level >= 1 ? 1.5f : 1f);
            _iceSpikeFieldWidth = UltraIceSpikesBaseWidth;
            _iceSpikeFieldHeight = UltraIceSpikesBaseHeight * (level >= 4 ? 2f : 1f);
            _iceSpikeFieldDamage = 10f * (level >= 2 ? 1.5f : 1f);
            _iceSpikeFieldOrigin = GlobalPosition;
            _iceSpikeFieldDir = _ultimateDir;
            _iceSpikeFieldRight = new Vector3(-_ultimateDir.Z, 0f, _ultimateDir.X).Normalized();

            SpawnUltimateVfx(
                "res://scenes/vfx/snowEffect/snowShockwave.tscn",
                _iceSpikeFieldOrigin + Vector3.Up * 0.1f,
                1.0f);
            SpawnIceSpikeVisuals();
            SpawnIceSpikeHitbox();

            _iceSpikeFieldActive = true;
            LogUltimateSmoke($"iceSpikesField length={_iceSpikeFieldLength} damage={_iceSpikeFieldDamage} power={level}");
        }

        private void SpawnIceSpikeVisuals()
        {
            var spikeScene = GD.Load<PackedScene>("res://gameAsset/models/bullet/iceShard/iceShard.gltf");
            if (spikeScene == null)
            {
                return;
            }

            var heightBoost = _iceSpikeFieldHeight / UltraIceSpikesBaseHeight;
            var maxLateral = _iceSpikeFieldWidth * 0.82f;
            // 成排的左右成对冰刺改为随机数量、随机横向位置、随机前进间距和随机生长节奏。
            for (var baseDistance = 0.35f; baseDistance <= _iceSpikeFieldLength;
                 baseDistance += RandUltimateRange(0.42f, 0.76f))
            {
                var count = GD.RandRange(1, 3);
                for (var i = 0; i < count; i++)
                {
                    var distance = Mathf.Clamp(
                        baseDistance + RandUltimateRange(-0.12f, 0.12f),
                        0.18f,
                        _iceSpikeFieldLength);
                    var lateral = _iceSpikeFieldRight * RandUltimateRange(-maxLateral, maxLateral);
                    var holder = new Node3D { Name = "IceSpike" };
                    GetParent().AddChild(holder);
                    holder.GlobalPosition = _iceSpikeFieldOrigin + _iceSpikeFieldDir * distance + lateral + Vector3.Up * 0.02f;
                    // 每根冰刺独立随机一个倾斜方向与角度，不再只做轻微左右摆动。
                    var tiltAngle = RandUltimateRange(0.08f, 0.75f);
                    var tiltAzimuth = GD.Randf() * Mathf.Tau;
                    holder.GlobalRotation = new Vector3(
                        Mathf.Sin(tiltAzimuth) * tiltAngle,
                        GD.Randf() * Mathf.Tau,
                        Mathf.Cos(tiltAzimuth) * tiltAngle);
                    var heightScale = RandUltimateRange(0.6f, 1.9f) * heightBoost;
                    var widthScale = RandUltimateRange(0.65f, 1.4f);
                    var depthScale = RandUltimateRange(0.65f, 1.4f);
                    var finalScale = new Vector3(widthScale, heightScale, depthScale);
                    holder.Scale = new Vector3(0.01f, 0.01f, 0.01f);

                    var model = spikeScene.Instantiate<Node3D>();
                    model.Name = "IceSpikeModel";
                    holder.AddChild(model);
                    ApplyIceSpikeGlow(model);

                    var delay = Mathf.Max(
                        0f,
                        distance / Mathf.Max(_iceSpikeFieldGrowSpeed, 0.1f)
                        + RandUltimateRange(-0.10f, 0.16f));
                    var growTime = RandUltimateRange(0.14f, 0.26f);
                    var fadeDelay = Mathf.Max(0f, UltraIceSpikesDuration - delay - growTime - 0.22f);
                    var tween = CreateTween();
                    tween.TweenInterval(delay);
                    tween.TweenProperty(holder, "scale", finalScale, growTime)
                        .SetEase(Tween.EaseType.Out)
                        .SetTrans(Tween.TransitionType.Back);
                    if (fadeDelay > 0.01f)
                    {
                        tween.TweenInterval(fadeDelay);
                    }

                    tween.TweenProperty(holder, "scale", new Vector3(0.01f, 0.01f, 0.01f), 0.22f)
                        .SetEase(Tween.EaseType.In);
                    tween.TweenCallback(Callable.From(() =>
                    {
                        if (IsInstanceValid(holder))
                        {
                            holder.QueueFree();
                        }
                    }));
                }
            }
        }

        /// <summary>
        /// 复制冰刺材质并加入蓝白色自发光，让雪刺自身发亮；暗色刻线只给少量发光，保留轮廓层次。
        /// </summary>
        private static void ApplyIceSpikeGlow(Node3D model)
        {
            var glowColor = new Color(0.4f, 0.75f, 1f, 1f);

            void GlowMesh(MeshInstance3D mesh)
            {
                if (mesh.Mesh == null)
                {
                    return;
                }

                for (var surface = 0; surface < mesh.Mesh.GetSurfaceCount(); surface++)
                {
                    if (mesh.GetActiveMaterial(surface) is not BaseMaterial3D source)
                    {
                        continue;
                    }

                    var copy = (BaseMaterial3D)source.Duplicate();
                    var albedo = source.AlbedoColor;
                    var luminance = albedo.R * 0.2126f + albedo.G * 0.7152f + albedo.B * 0.0722f;
                    copy.EmissionEnabled = true;
                    copy.Emission = glowColor;
                    copy.EmissionEnergyMultiplier = luminance < 0.3f ? 0.18f : 0.6f;
                    mesh.SetSurfaceOverrideMaterial(surface, copy);
                }
            }

            if (model is MeshInstance3D rootMesh)
            {
                GlowMesh(rootMesh);
            }

            foreach (var node in model.FindChildren("*", "MeshInstance3D", true, false))
            {
                if (node is MeshInstance3D mesh)
                {
                    GlowMesh(mesh);
                }
            }
        }

        /// <summary>
        /// 地刺的命中区域独立于冰刺模型：实例化一个盒型 Area3D，按地刺生长长度扩展。
        /// 冰刺模型只有装饰作用，随机倾斜/缩放不会改变命中范围。
        /// </summary>
        private void SpawnIceSpikeHitbox()
        {
            FreeIceSpikeHitbox();
            var scene = GD.Load<PackedScene>("res://scenes/bullets/iceSpikeHitbox.tscn");
            if (scene == null || scene.Instantiate() is not Area3D hitbox)
            {
                return;
            }

            var parent = GetParent();
            if (parent == null)
            {
                hitbox.QueueFree();
                return;
            }

            parent.AddChild(hitbox);
            hitbox.Name = "IceSpikeHitbox";
            hitbox.CollisionLayer = 0;
            hitbox.CollisionMask = 1;       // 玩家与木桩的身体都在第 1 层
            hitbox.Monitoring = true;
            hitbox.Monitorable = false;
            _iceSpikeHitbox = hitbox;

            var shapeNode = hitbox.GetNodeOrNull<CollisionShape3D>("HitShape");
            if (shapeNode?.Shape is BoxShape3D box)
            {
                // 预制体里的形状资源会被多个地刺共享，运行时复制一份再改尺寸。
                _iceSpikeHitboxShape = (BoxShape3D)box.Duplicate();
                shapeNode.Shape = _iceSpikeHitboxShape;
            }

            UpdateIceSpikeHitbox(0.01f);
        }

        private void UpdateIceSpikeHitbox(float grownLength)
        {
            if (_iceSpikeHitbox == null || !IsInstanceValid(_iceSpikeHitbox) || _iceSpikeHitboxShape == null)
            {
                return;
            }

            var length = Mathf.Max(grownLength, 0.01f);
            // 下沿向地下延伸0.3米，正好覆盖站在地面上的角色胶囊；上沿等于地刺设计高度。
            _iceSpikeHitboxShape.Size = new Vector3(
                _iceSpikeFieldWidth * 2f,
                _iceSpikeFieldHeight + 0.3f,
                length);

            var yaw = Mathf.Atan2(_iceSpikeFieldDir.X, _iceSpikeFieldDir.Z);
            _iceSpikeHitbox.GlobalRotation = new Vector3(0f, yaw, 0f);
            var centerHeight = (_iceSpikeFieldHeight - 0.3f) * 0.5f;
            _iceSpikeHitbox.GlobalPosition = _iceSpikeFieldOrigin
                + _iceSpikeFieldDir * (length * 0.5f)
                + Vector3.Up * centerHeight;
        }

        private void FreeIceSpikeHitbox()
        {
            if (_iceSpikeHitbox != null && IsInstanceValid(_iceSpikeHitbox))
            {
                _iceSpikeHitbox.QueueFree();
            }

            _iceSpikeHitbox = null;
            _iceSpikeHitboxShape = null;
            _iceSpikeOverlapIds.Clear();
        }

        public override void _ExitTree()
        {
            FreeIceSpikeHitbox();
        }

        private void TickUltimatePersistentEffects(float dt)
        {
            TickIceSpikeField(dt);
            TrimCurlingStonesIfNeeded(dt);
        }

        private void TickIceSpikeField(float dt)
        {
            if (!_iceSpikeFieldActive)
            {
                return;
            }

            _iceSpikeFieldTime += dt;
            if (_iceSpikeFieldTime >= UltraIceSpikesDuration)
            {
                _iceSpikeFieldActive = false;
                FreeIceSpikeHitbox();
                return;
            }

            var grownLength = Mathf.Min(_iceSpikeFieldLength, _iceSpikeFieldTime * _iceSpikeFieldGrowSpeed);
            UpdateIceSpikeHitbox(grownLength);

            _iceSpikeFieldTick -= dt;
            if (_iceSpikeFieldTick > 0f)
            {
                return;
            }

            _iceSpikeFieldTick += UltraIceSpikesTickInterval;

            _iceSpikeOverlapIds.Clear();
            if (_iceSpikeHitbox != null && IsInstanceValid(_iceSpikeHitbox))
            {
                foreach (var body in _iceSpikeHitbox.GetOverlappingBodies())
                {
                    if (body != null)
                    {
                        _iceSpikeOverlapIds.Add(body.GetInstanceId());
                    }
                }
            }

            var seen = new HashSet<ulong>();
            foreach (var group in new[] { "player", "trainingDummy" })
            {
                foreach (var node in GetTree().GetNodesInGroup(group))
                {
                    if (node is not PlayerController target || target == this || !IsInstanceValid(target) || target.IsDead)
                    {
                        continue;
                    }

                    if (!seen.Add(target.GetInstanceId()) || !IsUltimateEnemy(target) || target.IsInvulnerable)
                    {
                        continue;
                    }

                    if (!_iceSpikeOverlapIds.Contains(target.GetInstanceId()))
                    {
                        continue;
                    }

                    var side = _iceSpikeFieldRight * (GD.Randf() < 0.5f ? -1f : 1f);
                    var damage = _iceSpikeFieldDamage;
                    DamageUltimatePlayer(target, damage, side, 0.35f, 7.2f, 1.15f);
                }
            }

            foreach (var node in GetTree().GetNodesInGroup("trainingDummy"))
            {
                if (node is not TrainingDummy dummy || dummy.IsDead)
                {
                    continue;
                }

                if (!_iceSpikeOverlapIds.Contains(dummy.GetInstanceId()))
                {
                    continue;
                }

                DamageUltimateDummy(dummy, _iceSpikeFieldDamage);
            }
        }

        // ---------------------------------------------------------------- 骑士踢

        private void StartKnightKick()
        {
            _ultimateTime = 0f;
            _ultimatePhase = 0;
            _ultimatePulseTimer = 0f;
            _knightAuxTime = 0f;
            _knightSecondKick = false;
            _knightTarget = null;
            _knightDummyTarget = null;
            _knightFallbackGround = new Vector3(GlobalPosition.X, 0.16f, GlobalPosition.Z);
            _ultimateYawRestore = Rotation.Y;
            _ultimateFinalYaw = Rotation.Y;
            StopKnightKickTrail();
            StopKnightKickDive();
            EnsureKnightKickDivePose();
            StartKnightKickTrail();

            PlayClipForce("Jump");
            var riseSpeed = _ultimatePowerLevel >= 2 ? 12.5f : 9.0f;
            Velocity = new Vector3(0f, riseSpeed, 0f);
            PlayUltimateSfx("res://gameAsset/audios/sfx/jump/jump_double.ogg", 0f, 8f, 35f);
        }

        private void EnsureKnightKickDivePose()
        {
            if (_knightKickDivePose != null || _anims == null || !IsInstanceValid(_anims))
            {
                return;
            }

            Skeleton3D? skeleton = null;
            foreach (var child in FindChildren("*", "Skeleton3D", true, false))
            {
                skeleton = child as Skeleton3D;
                if (skeleton != null)
                {
                    break;
                }
            }

            if (skeleton == null)
            {
                return;
            }

            _knightKickSkeleton = skeleton;
            _knightKickFootBone = skeleton.FindBone("J_Bip_R_Foot");

            // 找到包含骨架的直接子视觉根（通常是 Cirno 实例的根节点）。
            Node? visualNode = skeleton;
            while (visualNode != null && visualNode.GetParent() != this)
            {
                visualNode = visualNode.GetParent();
            }

            var knightVisual = visualNode as Node3D;
            _knightKickDivePose = new KnightKickDivePose
            {
                Name = "KnightKickDivePose",
                Skeleton = skeleton,
                Visual = knightVisual,
                VisualRestQuaternion = knightVisual?.Quaternion ?? Quaternion.Identity,
                Active = false,
            };

            // 放在 AnimationPlayer 下，确保基础动画写入骨骼后再覆盖下踢姿势。
            _anims.AddChild(_knightKickDivePose);
        }

        private void StartKnightKickDive()
        {
            EnsureKnightKickDivePose();
            if (_knightKickDivePose != null && IsInstanceValid(_knightKickDivePose))
            {
                _knightKickDivePose.TiltXDegrees = 0f;
                _knightKickDivePose.Active = true;
            }

            if (_knightKickFootEffect != null && IsInstanceValid(_knightKickFootEffect))
            {
                _knightKickFootEffect.QueueFree();
            }

            _knightKickFootEffect = null;
            var scene = GD.Load<PackedScene>("res://scenes/vfx/character/knightKickFootAura.tscn");
            if (scene == null)
            {
                return;
            }

            var effect = scene.Instantiate<Node3D>();
            effect.Name = "KnightKickFootAura";
            effect.TopLevel = true;
            AddChild(effect);
            _knightKickFootEffect = effect;
            UpdateKnightKickFootEffectTransform();
            BeginKnightKickRibbon();

            if (effect.GetNodeOrNull<GpuParticles3D>("IceBurst") is { } burst)
            {
                burst.Restart();
            }
        }

        private void StopKnightKickDive()
        {
            if (_knightKickDivePose != null && IsInstanceValid(_knightKickDivePose))
            {
                _knightKickDivePose.Active = false;
            }

            if (_knightKickFootEffect != null && IsInstanceValid(_knightKickFootEffect))
            {
                _knightKickFootEffect.QueueFree();
            }

            _knightKickFootEffect = null;
        }

        private void UpdateKnightKickFootEffectTransform()
        {
            if (_knightKickFootEffect == null || !IsInstanceValid(_knightKickFootEffect))
            {
                return;
            }

            if (_knightKickSkeleton == null || !IsInstanceValid(_knightKickSkeleton) || _knightKickFootBone < 0)
            {
                return;
            }

            var skeletonGlobal = _knightKickSkeleton.GlobalTransform;
            var footPose = _knightKickSkeleton.GetBoneGlobalPose(_knightKickFootBone);
            var footPosition = skeletonGlobal * footPose.Origin;
            var footOffset = skeletonGlobal.Basis.Orthonormalized() * (Vector3.Down * 0.06f);
            _knightKickFootEffect.GlobalPosition = footPosition + footOffset;
            _knightKickFootEffect.GlobalRotation = new Vector3(0f, Rotation.Y, 0f);
        }

        private void StartKnightKickTrail()
        {
            if (_knightKickTrail != null && IsInstanceValid(_knightKickTrail))
            {
                return;
            }

            var scene = GD.Load<PackedScene>("res://scenes/vfx/character/knightKickTrail.tscn");
            if (scene == null)
            {
                return;
            }

            var trail = scene.Instantiate<Node3D>();
            trail.Name = "KnightKickTrail";
            trail.TopLevel = true;
            AddChild(trail);
            _knightKickTrail = trail;
            UpdateKnightKickTrailTransform();

            foreach (var child in trail.GetChildren())
            {
                if (child is GpuParticles3D particles)
                {
                    particles.Emitting = true;
                    particles.Restart();
                }
            }
        }

        private void UpdateKnightKickTrailTransform()
        {
            if (_knightKickTrail == null || !IsInstanceValid(_knightKickTrail))
            {
                return;
            }

            if (_knightKickSkeleton != null && IsInstanceValid(_knightKickSkeleton) && _knightKickFootBone >= 0)
            {
                var skeletonGlobal = _knightKickSkeleton.GlobalTransform;
                var footPose = _knightKickSkeleton.GetBoneGlobalPose(_knightKickFootBone);
                var footPosition = skeletonGlobal * footPose.Origin;
                var footOffset = skeletonGlobal.Basis.Orthonormalized() * (Vector3.Down * 0.06f);
                _knightKickTrail.GlobalPosition = footPosition + footOffset;
            }
            else
            {
                _knightKickTrail.GlobalPosition = GlobalPosition + Vector3.Up * 0.65f;
            }

            _knightKickTrail.GlobalRotation = new Vector3(0f, Rotation.Y, 0f);
        }

        private void BeginKnightKickRibbon()
        {
            if (_knightKickTrail == null || !IsInstanceValid(_knightKickTrail))
            {
                return;
            }

            foreach (var child in _knightKickTrail.GetChildren())
            {
                if (child is KnightKickTrailRibbon ribbon)
                {
                    ribbon.BeginTrail();
                }
            }
        }

        private void StopKnightKickRibbon()
        {
            if (_knightKickTrail == null || !IsInstanceValid(_knightKickTrail))
            {
                return;
            }

            foreach (var child in _knightKickTrail.GetChildren())
            {
                if (child is KnightKickTrailRibbon ribbon)
                {
                    ribbon.StopTrail();
                }
            }
        }

        private void StopKnightKickTrail()
        {
            var trail = _knightKickTrail;
            _knightKickTrail = null;
            if (trail == null || !IsInstanceValid(trail))
            {
                return;
            }

            foreach (var child in trail.GetChildren())
            {
                if (child is GpuParticles3D particles)
                {
                    particles.Emitting = false;
                }
                else if (child is KnightKickTrailRibbon ribbon)
                {
                    ribbon.StopTrail();
                }
            }

            // 让已经喷出的拖尾粒子自然跑完生命周期后再回收，不在命中瞬间硬切。
            var tween = CreateTween();
            tween.TweenInterval(0.8f);
            tween.TweenCallback(Callable.From(() =>
            {
                if (IsInstanceValid(trail))
                {
                    trail.QueueFree();
                }
            }));
        }

        private void UpdateKnightKick(float dt)
        {
            UpdateKnightKickTrailTransform();
            var level = _ultimatePowerLevel;
            _ultimateTime += dt;

            if (_ultimatePhase == 0)
            {
                var riseSpeed = level >= 2 ? 12.5f : 9.0f;
                Velocity = new Vector3(0f, riseSpeed, 0f);

                if (_ultimateTime >= (level >= 2 ? 0.22f : 0.32f))
                {
                    ChooseKnightKickTarget();
                    _ultimatePhase = 1;
                    _ultimateTime = 0f;
                    _ultimatePulseTimer = 0f;
                    PlayClipForce("Float");
                    StartKnightKickDive();
                }

                return;
            }

            if (_ultimatePhase != 1)
            {
                return;
            }

            var targetPoint = GetKnightKickTargetPoint();
            var origin = GlobalPosition + Vector3.Up * 0.9f;
            var toTarget = targetPoint - origin;
            if (toTarget.LengthSquared() < 0.001f)
            {
                toTarget = Vector3.Down;
            }

            var dir = toTarget.Normalized();
            var diveSpeed = level >= 2 ? 27f : 18f;
            Velocity = dir * diveSpeed;
            var yaw = Mathf.Atan2(dir.X, dir.Z);
            Rotation = new Vector3(0f, yaw, 0f);
            _ultimateYawRestore = yaw;

            // 当前踢向越偏下，身体前倾越明显；目标在头顶方向时允许轻微后仰。
            if (_knightKickDivePose != null && IsInstanceValid(_knightKickDivePose))
            {
                var descentDegrees = Mathf.RadToDeg(Mathf.Asin(Mathf.Clamp(-dir.Y, -1f, 1f)));
                _knightKickDivePose.TiltXDegrees = Mathf.Clamp(
                    descentDegrees * KnightKickBodyTiltPerDescent,
                    KnightKickBodyTiltMin,
                    KnightKickBodyTiltMax);
            }

            UpdateKnightKickFootEffectTransform();

            if (_knightTarget != null && IsInstanceValid(_knightTarget) && _knightTarget.IsDead)
            {
                _knightTarget = null;
            }

            if (_knightDummyTarget != null && (!IsInstanceValid(_knightDummyTarget) || _knightDummyTarget.IsDead))
            {
                _knightDummyTarget = null;
            }

            var nearby = HasKnightKickEnemyNearby(GlobalPosition, 1.1f);
            var targetClose = targetPoint.DistanceTo(GlobalPosition) <= 0.85f;
            if (nearby || targetClose || IsOnFloor())
            {
                ApplyKnightKickImpact(level, targetClose && !nearby);
                return;
            }

            if (_ultimateTime >= 1.15f)
            {
                FinishUltimateSkill();
            }
        }

        private void ChooseKnightKickTarget()
        {
            var best = (PlayerController?)null;
            var bestDistance = float.MaxValue;
            foreach (var candidate in GetUltimateEnemyPlayers(GlobalPosition, 18f))
            {
                if (candidate == null || !IsInstanceValid(candidate) || candidate.IsDead)
                {
                    continue;
                }

                var distance = candidate.GlobalPosition.DistanceTo(GlobalPosition);
                if (distance < bestDistance)
                {
                    best = candidate;
                    bestDistance = distance;
                }
            }

            if (best != null)
            {
                _knightTarget = best;
                _knightDummyTarget = null;
                return;
            }

            var bestDummy = (TrainingDummy?)null;
            var bestDummyDistance = float.MaxValue;
            foreach (var dummy in GetUltimateDummies(GlobalPosition, 18f))
            {
                var distance = dummy.GlobalPosition.DistanceTo(GlobalPosition);
                if (distance < bestDummyDistance)
                {
                    bestDummy = dummy;
                    bestDummyDistance = distance;
                }
            }

            _knightTarget = null;
            _knightDummyTarget = bestDummy;
        }

        private Vector3 GetKnightKickTargetPoint()
        {
            if (_knightTarget != null && IsInstanceValid(_knightTarget))
            {
                return _knightTarget.GlobalPosition + Vector3.Up * 0.92f;
            }

            if (_knightDummyTarget != null && IsInstanceValid(_knightDummyTarget))
            {
                return _knightDummyTarget.GlobalPosition + Vector3.Up * 0.85f;
            }

            return _knightFallbackGround;
        }

        private bool HasKnightKickEnemyNearby(Vector3 center, float radius)
        {
            foreach (var candidate in GetUltimateEnemyPlayers(center, radius))
            {
                if (candidate != null && IsInstanceValid(candidate) && !candidate.IsDead)
                {
                    return true;
                }
            }

            foreach (var dummy in GetUltimateDummies(center, radius))
            {
                if (dummy != null && !dummy.IsDead)
                {
                    return true;
                }
            }

            return false;
        }

        private void ApplyKnightKickImpact(int level, bool groundOnly)
        {
            var hitRadius = 2.05f;
            var damage = 30f * (level >= 1 ? 1.5f : 1f);
            var horizontal = 8.5f * (level >= 3 ? 1.35f : 1f);
            var upward = 5.8f;
            var hitSomething = false;

            foreach (var target in GetUltimateEnemyPlayers(GlobalPosition + Vector3.Up * 0.85f, hitRadius))
            {
                var dir = target.GlobalPosition - GlobalPosition;
                dir.Y = 0f;
                if (dir.LengthSquared() < 0.001f)
                {
                    dir = _ultimateDir;
                }

                DamageUltimatePlayer(target, damage, dir.Normalized(), horizontal, upward, 1.75f);
                hitSomething = true;
            }

            foreach (var dummy in GetUltimateDummies(GlobalPosition + Vector3.Up * 0.85f, hitRadius))
            {
                DamageUltimateDummy(dummy, damage);
                hitSomething = true;
            }

            LogUltimateSmoke($"knightKickImpact hit={hitSomething} power={level} pos={GlobalPosition}");
            SpawnUltimateVfx(
                "res://scenes/vfx/character/knightKickImpact.tscn",
                new Vector3(GlobalPosition.X, 0.1f, GlobalPosition.Z),
                1f);
            StopKnightKickRibbon();
            PlayUltimateSfx("res://gameAsset/audios/sfx/jump/jump_land.ogg", 0f, 8f, 35f);

            if (hitSomething && level >= 4 && !_knightSecondKick)
            {
                _knightSecondKick = true;
                _knightTarget = null;
                _knightDummyTarget = null;
                ChooseKnightKickTarget();
                if (_knightTarget != null || _knightDummyTarget != null)
                {
                    StopKnightKickDive();
                    _ultimatePhase = 0;
                    _ultimateTime = 0f;
                    _ultimatePulseTimer = 0f;
                    Velocity = new Vector3(0f, level >= 2 ? 12.5f : 9f, 0f);
                    PlayClipForce("Jump");
                    return;
                }
            }

            if (!hitSomething && !groundOnly && _ultimateTime < 0.05f)
            {
                return;
            }

            FinishUltimateSkill();
        }

        // ---------------------------------------------------------------- 冰壶

        private void StartIceCurl()
        {
            _ultimateTime = 0f;
            _ultimatePhase = 0;
            _ultimatePulseTimer = 0f;
            _ultimateDir = GetUltimateAimDirectionFlat();
            _ultimateYawRestore = Mathf.Atan2(_ultimateDir.X, _ultimateDir.Z);
            FaceTarget(_ultimateDir);
            PlayAttackAnim("RangedAttack", _rangedAnimLength);
            PlayUltimateSfx("res://gameAsset/audios/sfx/weapon/snowball/snowball_throw.ogg", 0f, 7f, 32f);
        }

        private void UpdateIceCurl(float dt)
        {
            _ultimateTime += dt;
            Velocity = new Vector3(0f, Velocity.Y, 0f);
            if (_ultimatePhase == 0 && _ultimateTime >= 0.38f)
            {
                SpawnCurlingStone();
                SpawnUltimateVfx(
                    "res://scenes/vfx/snowEffect/snowShockwave.tscn",
                    new Vector3(GlobalPosition.X, 0.12f, GlobalPosition.Z),
                    0.9f);
                FinishUltimateSkill();
            }
        }

        private void SpawnCurlingStone()
        {
            var scene = GD.Load<PackedScene>("res://scenes/bullets/ultimateIceCurlStone.tscn");
            if (scene == null || scene.Instantiate() is not UltimateIceCurlStone stone)
            {
                return;
            }

            var cap = _ultimatePowerLevel >= 2 ? 5 : 3;
            TrimCurlingStones(cap);

            stone.Caster = this;
            stone.PowerLevel = _ultimatePowerLevel;
            stone.SizeScale = _ultimatePowerLevel >= 3 ? 2f : 1f;
            stone.InitialVelocity = _ultimateDir * 10.5f;
            stone.SpawnStamp = Time.GetTicksMsec();
            GetParent().AddChild(stone);
            var spawnOffset = 0.95f * stone.SizeScale;
            stone.GlobalPosition = new Vector3(
                GlobalPosition.X + _ultimateDir.X * spawnOffset,
                GlobalPosition.Y + 0.37f * stone.SizeScale,
                GlobalPosition.Z + _ultimateDir.Z * spawnOffset);
            LogUltimateSmoke($"iceCurlStone spawned power={_ultimatePowerLevel} size={stone.SizeScale}");
        }

        private void TrimCurlingStonesIfNeeded(float dt)
        {
            _curlingStoneTrimTimer -= dt;
            if (_curlingStoneTrimTimer > 0f)
            {
                return;
            }

            _curlingStoneTrimTimer = 0.5f;
            var cap = PowerLevel >= 2 ? 5 : 3;
            TrimCurlingStones(cap);
        }

        private void TrimCurlingStones(int cap)
        {
            var owned = new List<UltimateIceCurlStone>();
            foreach (var node in GetTree().GetNodesInGroup("ultimateIceCurlStone"))
            {
                if (node is UltimateIceCurlStone stone && IsInstanceValid(stone) && stone.Caster == this
                    && !stone.IsCarried)
                {
                    owned.Add(stone);
                }
            }

            owned.Sort((a, b) => a.SpawnStamp.CompareTo(b.SpawnStamp));
            while (owned.Count > cap && owned.Count > 0)
            {
                var oldest = owned[0];
                owned.RemoveAt(0);
                if (IsInstanceValid(oldest))
                {
                    oldest.BeginVanish();
                }
            }
        }

        // ---------------------------------------------------------------- 冷冻光束

        private void StartFreezingBeam()
        {
            _ultimateTime = 0f;
            _ultimatePhase = 0;
            ClearFreezingBeamLock();

            Vector3 lockedPoint = default;
            _freezingBeamLockHitbox = _botActive ? null : FindMouseHoverEnemyHitbox(out lockedPoint);
            _freezingBeamAimLocked = _freezingBeamLockHitbox != null;
            _freezingBeamAimPoint = _freezingBeamAimLocked ? lockedPoint : GetAimPoint();
            _ultimateDir = GetFreezingBeamAimDirection(_freezingBeamAimPoint);
            _ultimateYawRestore = Mathf.Atan2(_ultimateDir.X, _ultimateDir.Z);

            // 狙击瞄准：鼠标命中可攻击目标时锁定该目标；否则仍然自由瞄准鼠标。
            FaceUltimateDirection(_ultimateDir);
            PlayAttackAnim("RangedAttack", _rangedAnimLength);
            PlayUltimateSfx("res://gameAsset/audios/sfx/weapon/frostRay/frostRay_energyCharge.ogg", -4f, 6f, 30f);
        }

        private void UpdateFreezingBeam(float dt)
        {
            _ultimateTime += dt;
            if (_ultimatePhase == 0)
            {
                RefreshFreezingBeamAim(dt);
                if (_ultimateTime >= FreezingBeamWindupDuration)
                {
                    FireFreezingBeams();
                    _ultimatePhase = 1;
                    _ultimateTime = 0f;
                }

                return;
            }

            if (_ultimatePhase == 1 && _ultimateTime >= FreezingBeamRecoveryDuration)
            {
                FinishUltimateSkill();
            }
        }

        /// <summary>前摇期间维护狙击锁定：优先锁定鼠标指向的敌人并跟踪其受击盒；失去目标后回退到鼠标地面点。</summary>
        private void RefreshFreezingBeamAim(float dt)
        {
            if (!_botActive && !_freezingBeamAimLocked)
            {
                var candidate = FindMouseHoverEnemyHitbox(out var candidatePoint);
                if (candidate != null)
                {
                    _freezingBeamLockHitbox = candidate;
                    _freezingBeamAimLocked = true;
                    _freezingBeamAimPoint = candidatePoint;
                    LogUltimateSmoke($"freezingBeamAimLock {candidate.Owner3D?.Name}");
                }
            }

            if (_freezingBeamAimLocked)
            {
                if (_freezingBeamLockHitbox != null && IsInstanceValid(_freezingBeamLockHitbox)
                    && IsFreezingBeamTarget(_freezingBeamLockHitbox.Owner3D))
                {
                    _freezingBeamAimPoint = HitboxCenter(_freezingBeamLockHitbox);
                }
                else
                {
                    _freezingBeamAimLocked = false;
                    _freezingBeamLockHitbox = null;
                }
            }

            if (!_freezingBeamAimLocked)
            {
                _freezingBeamAimPoint = GetAimPoint();
            }

            _ultimateDir = GetFreezingBeamAimDirection(_freezingBeamAimPoint);
            if (_ultimateDir.LengthSquared() > 0.0001f)
            {
                var yaw = Mathf.Atan2(_ultimateDir.X, _ultimateDir.Z);
                _ultimateYawRestore = yaw;
                var turn = 1f - Mathf.Exp(-dt * 24f);
                Rotation = new Vector3(0f, Mathf.LerpAngle(Rotation.Y, yaw, turn), 0f);
            }
        }

        private Vector3 GetFreezingBeamAimDirection(Vector3 aimPoint)
        {
            var origin = GlobalPosition + Vector3.Up * FreezingBeamHeight;
            var direction = aimPoint - origin;
            direction.Y = 0f;
            if (direction.LengthSquared() < 0.0001f)
            {
                direction = new Vector3(Mathf.Sin(Rotation.Y), 0f, Mathf.Cos(Rotation.Y));
            }

            return direction.Normalized();
        }

        private void ClearFreezingBeamLock()
        {
            _freezingBeamLockHitbox = null;
            _freezingBeamAimLocked = false;
        }

        private void FireFreezingBeams()
        {
            ClearFreezingBeamLock();
            var scene = GD.Load<PackedScene>("res://scenes/bullets/freezingBeam.tscn");
            if (scene == null)
            {
                return;
            }

            var level = _ultimatePowerLevel;
            var widthScale = level >= 1 ? 1.5f : 1f;
            var damage = FreezingBeamBaseDamage * (level >= 2 ? 1.5f : 1f);
            var length = FreezingBeamBaseLength * (level >= 3 ? 1.5f : 1f);
            var trailSnowballs = level >= 4;
            var baseYaw = Mathf.Atan2(_ultimateDir.X, _ultimateDir.Z);
            var parent = GetParent();
            if (parent == null)
            {
                return;
            }

            for (var i = -1; i <= 1; i++)
            {
                var yaw = baseYaw + Mathf.DegToRad(FreezingBeamFanHalfAngleDegrees * i);
                var dir = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
                if (scene.Instantiate() is not FreezingBeamProjectile beam)
                {
                    continue;
                }

                beam.Shooter = this;
                beam.Direction = dir;
                beam.Length = length;
                beam.Speed = FreezingBeamSpeed;
                beam.MaxTravel = FreezingBeamMaxTravel;
                beam.WidthScale = widthScale;
                beam.HitRadius = FreezingBeamBaseHitRadius * widthScale;
                beam.Damage = damage;
                beam.DamageInterval = FreezingBeamDamageInterval;
                beam.LengthLossPerHit = FreezingBeamLengthLossPerHit;
                beam.TrailSnowballs = trailSnowballs;

                parent.AddChild(beam);
                var tailOrigin = GlobalPosition + Vector3.Up * FreezingBeamHeight
                    + dir * FreezingBeamMuzzleOffset;
                beam.GlobalPosition = tailOrigin;
                beam.Rotation = new Vector3(0f, yaw, 0f);
            }

            var muzzlePosition = GlobalPosition + Vector3.Up * FreezingBeamHeight
                + _ultimateDir * FreezingBeamMuzzleOffset;
            SpawnUltimateVfx(
                "res://scenes/vfx/snowEffect/snowShockwave.tscn",
                muzzlePosition,
                0.62f,
                baseYaw);
            SpawnUltimateVfx(
                "res://scenes/vfx/snowEffect/snowPuff.tscn",
                muzzlePosition + _ultimateDir * 0.2f,
                0.75f);
            PlayUltimateSfx("res://gameAsset/audios/sfx/weapon/frostRay/frostRay_beam.ogg", -2f, 7f, 34f);
            LogUltimateSmoke(
                $"freezingBeam rays=3 length={length:0.0} width={widthScale:0.0} damage={damage:0.0} trail={trailSnowballs} power={level}");
        }

        // ---------------------------------------------------------------- 寒冰破片

        private void StartIceFragment()
        {
            _ultimateTime = 0f;
            _ultimatePhase = 0;
            _ultimateDir = GetUltimateAimDirection3D();
            _ultimateYawRestore = Mathf.Atan2(_ultimateDir.X, _ultimateDir.Z);
            FaceTarget(_ultimateDir);
            _fragmentShotsToFire = _ultimatePowerLevel >= 4 ? 2 : 1;
            _fragmentShotsFired = 0;
            _fragmentShotDelay = 0f;
            PlayAttackAnim("RangedAttack", _rangedAnimLength);
            PlayUltimateSfx("res://gameAsset/audios/sfx/weapon/snowball/snowball_throw.ogg", 0f, 7f, 32f);
        }

        private void UpdateIceFragment(float dt)
        {
            _ultimateTime += dt;
            if (_ultimatePhase == 0)
            {
                if (_ultimateTime >= 0.22f)
                {
                    FireIceFragmentShot();
                    _fragmentShotsFired++;
                    if (_fragmentShotsFired < _fragmentShotsToFire)
                    {
                        _ultimatePhase = 1;
                        _ultimateTime = 0f;
                    }
                    else
                    {
                        _ultimatePhase = 2;
                        _ultimateTime = 0f;
                    }
                }

                return;
            }

            if (_ultimatePhase == 1)
            {
                if (_ultimateTime >= 0.22f)
                {
                    FireIceFragmentShot();
                    _fragmentShotsFired++;
                    _ultimatePhase = 2;
                    _ultimateTime = 0f;
                }

                return;
            }

            if (_ultimatePhase == 2 && _ultimateTime >= 0.36f)
            {
                FinishUltimateSkill();
            }
        }

        private void FireIceFragmentShot()
        {
            var scene = GD.Load<PackedScene>("res://scenes/bullets/iceFragmentMissile.tscn");
            if (scene == null || scene.Instantiate() is not SnowMissile shot)
            {
                return;
            }

            var level = _ultimatePowerLevel;
            var speed = 8f * (level >= 1 ? 2f : 1f);
            var dir = GetUltimateAimDirection3D();
            FaceUltimateDirection(dir);
            shot.StartSpeed = speed;
            shot.Acceleration = 0f;
            shot.MaxDistance = 18f;
            shot.ExplosionRadius = 2.25f;
            shot.Damage = 22f;
            shot.Direction = dir;
            shot.Shooter = this;
            shot.IgnoreAllies = true;
            shot.Exploded += (missile) => SpawnIceFragmentShards(missile, level);
            GetParent().AddChild(shot);
            shot.GlobalPosition = GlobalPosition + Vector3.Up * 1.08f + dir * 0.75f;
            LogUltimateSmoke($"iceFragmentShot speed={speed} power={level}");
            SpawnUltimateVfx("res://scenes/vfx/snowEffect/snowPuff.tscn", GlobalPosition + Vector3.Up * 1.15f + dir * 0.8f, 0.55f);
        }

        private void SpawnIceFragmentShards(SnowMissile missile, int level)
        {
            if (missile == null || !IsInstanceValid(missile))
            {
                return;
            }

            var origin = missile.GlobalPosition;
            var count = level >= 2 ? 12 : 8;
            LogUltimateSmoke($"iceFragmentShards count={count} power={level}");
            // 破片只做较小范围的二次散射，避免像烟花一样被抛到高空。
            var speed = 7f * (level >= 1 ? 2f : 1f);
            var damage = 8f * (level >= 3 ? 1.25f : 1f);
            var scale = 1.4f * (level >= 3 ? 1.25f : 1f);
            var scene = GD.Load<PackedScene>("res://scenes/bullets/snowKunai.tscn");
            if (scene == null)
            {
                return;
            }

            for (var i = 0; i < count; i++)
            {
                var yaw = GD.Randf() * Mathf.Tau;
                var vertical = RandUltimateRange(-0.1f, 0.3f);
                var horizontal = Mathf.Sqrt(Mathf.Max(0f, 1f - vertical * vertical));
                var dir = new Vector3(Mathf.Cos(yaw) * horizontal, vertical, Mathf.Sin(yaw) * horizontal).Normalized();
                if (scene.Instantiate() is not Snowball shard)
                {
                    continue;
                }

                shard.Shooter = this;
                shard.IgnoreAllies = true;
                shard.Damage = damage;
                shard.Lifetime = 1.9f;
                shard.StraightDistance = 2.5f;
                shard.Gravity = 20f;
                shard.Velocity = dir * speed;
                shard.Scale = Vector3.One * scale;
                GetParent().AddChild(shard);
                shard.GlobalPosition = origin + dir * RandUltimateRange(0.1f, 0.4f);
            }

            PlayUltimateSfx("res://gameAsset/audios/sfx/weapon/snowball/snowball_hit.ogg", 2f, 8f, 35f);
        }

        // ---------------------------------------------------------------- 雪柱机枪

        private void UpdateSnowColumnMachine(float dt)
        {
            // 蓄力和发射期间持续追踪当前鼠标瞄准方向，身体与发射方向保持一致。
            FaceUltimateDirection(GetUltimateAimDirection3D());
            if (_ultimatePhase == 0)
            {
                var chargeTime = SnowColumnChargeTime(_ultimatePowerLevel);
                _ultimateTime += dt;
                _snowColumnChargeRatio = Mathf.Clamp(_ultimateTime / chargeTime, 0f, 1f);
                UpdateUltimateChargeLight(_snowColumnChargeRatio);

                _ultimateChargeFxTimer -= dt;
                if (_ultimateChargeFxTimer <= 0f)
                {
                    _ultimateChargeFxTimer = Mathf.Lerp(0.17f, 0.055f, _snowColumnChargeRatio);
                    _ultimateChargePulse += 1f;
                    var angle = GD.Randf() * Mathf.Tau;
                    var radius = RandUltimateRange(0.25f, 0.85f);
                    var offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                    SpawnUltimateVfx(
                        "res://scenes/vfx/snowEffect/snowPuff.tscn",
                        GlobalPosition + Vector3.Up * RandUltimateRange(0.35f, 1.55f) + offset,
                        Mathf.Lerp(0.28f, 0.68f, _snowColumnChargeRatio));
                    if (_ultimateChargePulse % 3f < 1f)
                    {
                        SpawnUltimateVfx(
                            "res://scenes/vfx/snowEffect/snowShockwave.tscn",
                            new Vector3(GlobalPosition.X, 0.1f, GlobalPosition.Z),
                            Mathf.Lerp(0.55f, 1.0f, _snowColumnChargeRatio));
                    }
                }

                // 真人必须主动松开 E 才会发射；即使蓄满也继续保持蓄力姿势和锁定。
                // 训练 Bot / 自动冒烟没有按键输入，蓄满后自动模拟松开。
                var humanReleased = !_botActive && !_ultimateSmokeMode && !Input.IsActionPressed("skill2");
                var botAutoRelease = (_botActive || _ultimateSmokeMode) && _snowColumnChargeRatio >= 1f;
                if (humanReleased || botAutoRelease)
                {
                    FireSnowColumnVolley();
                }
                else
                {
                    _attackLock = Mathf.Max(_attackLock, 0.2f);
                }

                return;
            }

            _ultimateTime += dt;
            _ultimateShotsTimer -= dt;
            while (_ultimateShotsTimer <= 0f && _ultimateShotsRemaining > 0)
            {
                _ultimateShotsTimer += 0.034f;
                FireSnowColumnProjectile();
                _ultimateShotsRemaining--;
            }

            if (_ultimateShotsRemaining <= 0)
            {
                FinishUltimateSkill();
            }
        }

        private void FireSnowColumnVolley()
        {
            _ultimateShotsRemaining = UltimateMinShots
                + Mathf.RoundToInt(_snowColumnChargeRatio * (UltimateMaxShots - UltimateMinShots));
            _ultimateShotsRemaining = Mathf.Clamp(_ultimateShotsRemaining, UltimateMinShots, UltimateMaxShots);
            _ultimateDir = GetUltimateAimDirection3D();
            LogUltimateSmoke($"snowColumnVolley shots={_ultimateShotsRemaining} charge={_snowColumnChargeRatio:0.00} power={_ultimatePowerLevel}");
            _ultimatePhase = 1;
            _ultimateTime = 0f;
            _ultimateShotsTimer = 0f;
            _attackLock = 0.72f;
            _lastActionId = "skill2";
            PlayAttackAnim("RangedAttack", _rangedAnimLength);
            SpawnUltimateVfx(
                "res://scenes/vfx/snowEffect/snowExplosion.tscn",
                GlobalPosition + Vector3.Up * 1.15f + _ultimateDir * 0.7f,
                0.55f);
            PlayUltimateSfx("res://gameAsset/audios/sfx/weapon/snowball/snowball_throw.ogg", 0f, 7f, 32f);
        }

        private void FireSnowColumnProjectile()
        {
            var level = _ultimatePowerLevel;
            var scene = GD.Load<PackedScene>("res://scenes/bullets/snowKunai.tscn");
            if (scene == null || scene.Instantiate() is not Snowball projectile)
            {
                return;
            }

            var aim = GetUltimateAimDirection3D();
            var spread = Mathf.DegToRad(level >= 4 ? 3f : 9f);
            var right = aim.Cross(Vector3.Up);
            if (right.LengthSquared() < 0.0001f)
            {
                right = Vector3.Right;
            }
            else
            {
                right = right.Normalized();
            }

            var up = right.Cross(aim).Normalized();
            var direction = aim
                .Rotated(up, RandUltimateRange(-spread, spread))
                .Rotated(right, RandUltimateRange(-spread, spread))
                .Normalized();

            projectile.Shooter = this;
            projectile.IgnoreAllies = true;
            projectile.Damage = UltraChargeBaseDamage * (level >= 1 ? 1.25f : 1f);
            projectile.Lifetime = 1.6f;
            projectile.StraightDistance = 4.5f;
            projectile.Gravity = 8f;
            projectile.PierceCount = level >= 4 ? 2 : 0;
            projectile.Velocity = direction * (UltraChargeBaseSpeed * (level >= 3 ? 1.5f : 1f));
            projectile.AlignToVelocity = true;
            projectile.Scale = Vector3.One * (SnowColumnProjectileBaseScale * (level >= 1 ? 1.35f : 1f));
            GetParent().AddChild(projectile);
            projectile.GlobalPosition = GlobalPosition + Vector3.Up * 1.1f + aim * 0.7f;
            LogUltimateSmoke($"snowColumnShot power={level} pierce={projectile.PierceCount}");
        }

        /// <summary>近战命中时给范围内的冰壶施加推力；所有玩家的普通近战都会走到这里。</summary>
        private void PushCurlingStonesFromMelee(Vector3 direction, float range, bool heavy)
        {
            var flatDir = new Vector3(direction.X, 0f, direction.Z);
            if (flatDir.LengthSquared() < 0.001f)
            {
                flatDir = new Vector3(Mathf.Sin(Rotation.Y), 0f, Mathf.Cos(Rotation.Y));
            }

            flatDir = flatDir.Normalized();
            foreach (var node in GetTree().GetNodesInGroup("ultimateIceCurlStone"))
            {
                if (node is not UltimateIceCurlStone stone || !IsInstanceValid(stone))
                {
                    continue;
                }

                var delta = stone.GlobalPosition - GlobalPosition;
                delta.Y = 0f;
                var distance = delta.Length();
                if (distance > range + 1.5f)
                {
                    continue;
                }

                if (distance > 0.05f && delta.Normalized().Dot(flatDir) < -0.15f)
                {
                    continue;
                }

                var push = distance > 0.05f ? delta.Normalized() : flatDir;
                stone.ApplyMeleePush(this, push, heavy ? 2f : 1.1f);
            }
        }

        private static float RandUltimateRange(float min, float max)
        {
            return min + GD.Randf() * (max - min);
        }

        /// <summary>立即把角色朝向转为给定方向；用于朝鼠标释放的必杀技，且会让技能结束后的朝向保持该方向。</summary>
        private void FaceUltimateDirection(Vector3 direction)
        {
            var flat = new Vector3(direction.X, 0f, direction.Z);
            if (flat.LengthSquared() < 0.0001f)
            {
                return;
            }

            var yaw = Mathf.Atan2(flat.X, flat.Z);
            Rotation = new Vector3(0f, yaw, 0f);
            _ultimateYawRestore = yaw;
            _ultimateDir = direction;
        }

        // ---------------------------------------------------------------- 输入/方向辅助

        private Vector3 GetUltimateSmokeTargetPoint()
        {
            var bestTarget = GlobalPosition
                + new Vector3(Mathf.Sin(Rotation.Y), 0f, Mathf.Cos(Rotation.Y)) * 5f
                + Vector3.Up * 0.9f;
            var bestDistance = float.MaxValue;

            foreach (var candidate in GetUltimateEnemyPlayers(GlobalPosition, 30f))
            {
                var distance = candidate.GlobalPosition.DistanceSquaredTo(GlobalPosition);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestTarget = candidate.GlobalPosition + Vector3.Up * 0.9f;
                }
            }

            foreach (var dummy in GetUltimateDummies(GlobalPosition, 30f))
            {
                var distance = dummy.GlobalPosition.DistanceSquaredTo(GlobalPosition);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestTarget = dummy.GlobalPosition + Vector3.Up * 0.85f;
                }
            }

            return bestTarget;
        }

        private Vector3 GetUltimateMoveDirection()
        {
            if (_ultimateSmokeMode && IsControllable)
            {
                var smokeDir = GetUltimateSmokeTargetPoint() - GlobalPosition;
                smokeDir.Y = 0f;
                if (smokeDir.LengthSquared() > 0.001f)
                {
                    return smokeDir.Normalized();
                }
            }

            var input = Vector2.Zero;
            if ((IsControllable || _botActive) && !IsControlLocked)
            {
                input = _botActive
                    ? _botMoveInput
                    : new Vector2(Input.GetAxis("moveLeft", "moveRight"), Input.GetAxis("moveUp", "moveDown"));
            }

            var direction = new Vector3(input.X, 0f, input.Y);
            if (direction.LengthSquared() < 0.01f)
            {
                direction = new Vector3(Mathf.Sin(Rotation.Y), 0f, Mathf.Cos(Rotation.Y));
            }

            return direction.Normalized();
        }

        private Vector3 GetUltimateAimDirection3D()
        {
            var origin = GlobalPosition + Vector3.Up * 1.05f;
            var target = _ultimateSmokeMode && IsControllable
                ? GetUltimateSmokeTargetPoint()
                : (AimHitboxPoint() ?? GetAimPoint());
            var direction = target - origin;
            if (direction.LengthSquared() < 0.001f)
            {
                direction = new Vector3(Mathf.Sin(Rotation.Y), 0f, Mathf.Cos(Rotation.Y));
            }

            return direction.Normalized();
        }

        private Vector3 GetUltimateAimDirectionFlat()
        {
            var direction = GetUltimateAimDirection3D();
            direction.Y = 0f;
            if (direction.LengthSquared() < 0.001f)
            {
                direction = new Vector3(Mathf.Sin(Rotation.Y), 0f, Mathf.Cos(Rotation.Y));
            }

            return direction.Normalized();
        }
    }
}
