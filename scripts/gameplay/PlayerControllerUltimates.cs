using System.Collections.Generic;
using CirnoSnowParty.Core;
using Godot;

namespace CirnoSnowParty.Gameplay
{
    public partial class PlayerController
    {
        private const int UltimateMaxShots = 16;
        private const int UltimateMinShots = 4;
        private const float UltimateSnowColumnChargeBase = 1.2f;
        private const float UltimateSnowColumnChargeFast = 0.8f;
        private bool _ultimateSmokeMode;
        private float _ultimateSmokeTimer;
        private int _ultimateSmokeSlot;

        private string _ultimateId = string.Empty;
        private int _ultimateSlotIndex = -1;
        private int _ultimatePowerLevel;
        private float _ultimateTime;
        private int _ultimatePhase;
        private float _ultimateSpinBaseYaw;
        private float _ultimateYawRestore;
        private float _ultimateSpinAccum;
        private Vector3 _ultimateDir = Vector3.Back;
        private bool _ultimateImmuneToInterrupt;
        private float _ultimateFinalYaw;
        private float _ultimateShotsTimer;
        private int _ultimateShotsRemaining;
        private int _fragmentShotsToFire;
        private int _fragmentShotsFired;
        private float _fragmentShotDelay;
        private float _knightRiseDuration;
        private float _knightDiveDuration;
        private PlayerController? _knightTarget;
        private TrainingDummy? _knightDummyTarget;
        private Vector3 _knightFallbackGround;
        private bool _knightSecondKick;
        private float _knightAuxTime;
        private KnightKickDivePose? _knightKickDivePose;
        private Skeleton3D? _knightKickSkeleton;
        private int _knightKickFootBone = -1;
        private Node3D? _knightKickFootEffect;
        private Node3D? _knightKickTrail;
        private OmniLight3D? _ultimateChargeLight;
        private float _ultimateChargeFxTimer;
        private float _ultimateChargePulse;
        private float _snowColumnChargeRatio;
        private bool _ultimateIceSpikesSpawned;

        /// <summary>小必杀技（Q）当前装备 id。</summary>
        public string SmallUltimateId => UltimateCatalog.Normalize(GameState.Instance?.SmallUltimate, UltimateSlot.Small);

        /// <summary>大必杀技（E）当前装备 id。</summary>
        public string BigUltimateId => UltimateCatalog.Normalize(GameState.Instance?.BigUltimate, UltimateSlot.Big);

        public bool IsUltimateActive => !string.IsNullOrEmpty(_ultimateId);
        public bool UltimateDebugSmoke => _ultimateSmokeMode;
        public bool IsUltimateCharging => _ultimateId == "snowColumnMachine" && _ultimatePhase == 0;
        /// <summary>冷冻冰雾正在按住维持一阶段；松开后直接进入二阶段。</summary>
        public bool IsFreezingMistChanneling => _ultimateId == "freezingMist" && _ultimatePhase == 0;
        public string ActiveUltimateId => _ultimateId;
        public float SmallUltimateCharge01 => _snowColumnChargeRatio;

        /// <summary>Q/E 的统一入口；必杀技没有时间冷却，只检查灵力、动作状态、空中规则等条件。大必杀技可打断正在释放的小必杀技。</summary>
        public bool TryUltimateSkill(int slot)
        {
            if (slot != 0 && slot != 1)
            {
                return false;
            }

            ScheduleCurlingStoneReleaseForAction();

            if (IsDead || IsControlLocked || IsLightHitStun || _perfectFreezeSpell != null || IsSpellActionActive)
            {
                return false;
            }

            // 大必杀技可以打断释放中的小必杀技；大必杀技之间不能互相打断，小必杀技也不能打断大必杀技。
            var preemptingSmallUltimate = slot == 1 && IsUltimateActive && _ultimateSlotIndex == 0;
            if (IsUltimateActive && !preemptingSmallUltimate)
            {
                return false;
            }

            if (!IsControllable && !_botActive)
            {
                return false;
            }

            var slotType = slot == 0 ? UltimateSlot.Small : UltimateSlot.Big;
            var selectedId = slot == 0 ? SmallUltimateId : BigUltimateId;
            var definition = UltimateCatalog.Get(selectedId);
            if (definition == null || definition.Slot != slotType)
            {
                return false;
            }

            if (Mana < definition.ManaCost)
            {
                return false;
            }

            if (!definition.CanCastInAir && !IsOnFloor())
            {
                return false;
            }

            if (definition.Id == "snowColumnMachine")
            {
                return BeginSnowColumnCharge(definition, slot, preemptingSmallUltimate);
            }

            var actionId = slot == 0 ? "skill1" : "skill2";
            var lockTime = UltimateLockTime(definition.Id, PowerLevel);
            if (!BeginAction(actionId, lockTime))
            {
                return false;
            }

            if (preemptingSmallUltimate)
            {
                PreemptCurrentUltimate($"big {definition.Id}");
            }

            CancelBasicChargesForUltimate();
            SheatheSword(force: true);

            Mana = Mathf.Max(0f, Mana - definition.ManaCost);
            BeginUltimateState(definition, slot);

            switch (definition.Id)
            {
                case "freezingMist":
                    StartFreezingMist();
                    break;
                case "swordSnowMachine":
                    StartSwordSnowMachine();
                    break;
                case "iceSpikes":
                    StartIceSpikes();
                    break;
                case "knightKick":
                    StartKnightKick();
                    break;
                case "iceCurl":
                    StartIceCurl();
                    break;
                case "iceFragment":
                    StartIceFragment();
                    break;
                case "freezingBeam":
                    StartFreezingBeam();
                    break;
                default:
                    FinishUltimateSkill();
                    return false;
            }

            LogUltimateSmoke($"start {definition.Id} slot={slot} power={_ultimatePowerLevel}");
            OnSkillPerformed?.Invoke(slot + 1);
            return true;
        }

        private bool BeginSnowColumnCharge(UltimateDefinition definition, int slot, bool preemptingSmallUltimate)
        {
            var chargeTime = SnowColumnChargeTime(PowerLevel);
            if (!BeginAction("skill2", chargeTime + 0.95f))
            {
                return false;
            }

            if (preemptingSmallUltimate)
            {
                PreemptCurrentUltimate($"big {definition.Id}");
            }

            CancelBasicChargesForUltimate();
            SheatheSword(force: true);

            Mana = Mathf.Max(0f, Mana - definition.ManaCost);
            BeginUltimateState(definition, slot);

            _ultimateTime = 0f;
            _ultimatePhase = 0;
            _snowColumnChargeRatio = 0f;
            _ultimateChargeFxTimer = 0f;
            _ultimateChargePulse = 0f;
            FaceUltimateDirection(GetUltimateAimDirection3D());
            PlayChargeAnim();
            EnsureUltimateChargeLight();
            PlayUltimateSfx("res://gameAsset/audios/sfx/weapon/frostRay/frostRay_energyCharge.ogg", 0f, 6f, 30f);
            LogUltimateSmoke($"start {definition.Id} slot={slot} power={_ultimatePowerLevel}");
            OnSkillPerformed?.Invoke(2);
            return true;
        }

        private void BeginUltimateState(UltimateDefinition definition, int slot)
        {
            _ultimateId = definition.Id;
            _ultimateSlotIndex = slot;
            _ultimatePowerLevel = PowerLevel;
            _ultimateTime = 0f;
            _ultimatePhase = 0;
            _ultimateSpinBaseYaw = Rotation.Y;
            _ultimateYawRestore = Rotation.Y;
            _ultimateSpinAccum = 0f;
            _ultimateImmuneToInterrupt = definition.Id == "freezingMist" && _ultimatePowerLevel >= 4;
            _ultimateShotsRemaining = 0;
            _fragmentShotsToFire = 0;
            _fragmentShotsFired = 0;
            _fragmentShotDelay = 0f;
            _knightTarget = null;
            _knightDummyTarget = null;
            _knightSecondKick = false;
            _knightAuxTime = 0f;
            _ultimateIceSpikesSpawned = false;
        }

        private static float UltimateLockTime(string id, int powerLevel)
        {
            return id switch
            {
                "freezingMist" => (powerLevel >= 1 ? 0.72f : 0.95f) + 0.2f,
                "swordSnowMachine" => 1.45f,
                "iceSpikes" => 0.75f,
                "knightKick" => 2.4f,
                "iceCurl" => 0.6f,
                "iceFragment" => 0.95f,
                "freezingBeam" => 0.9f,
                _ => 0.8f,
            };
        }

        private static float SnowColumnChargeTime(int powerLevel)
        {
            return powerLevel >= 2 ? UltimateSnowColumnChargeFast : UltimateSnowColumnChargeBase;
        }

        private void CancelBasicChargesForUltimate()
        {
            _charging = false;
            _chargeTimer = 0f;
            if (_rangedRing != null)
            {
                _rangedRing.Visible = false;
                _rangedRing.Progress = 0f;
            }

            _meleeCharging = false;
            _meleeChargeTimer = 0f;
            if (_meleeRing != null)
            {
                _meleeRing.Visible = false;
                _meleeRing.Progress = 0f;
            }

            _frostRay?.CancelFire();
        }

        /// <summary>在 HandleMovement/HandleVertical 之后调用，让必杀技可以覆盖速度而不破坏基础移动逻辑。</summary>
        private void UpdateUltimateSkill(float dt)
        {
            if (string.IsNullOrEmpty(_ultimateId))
            {
                return;
            }

            switch (_ultimateId)
            {
                case "freezingMist":
                    UpdateFreezingMist(dt);
                    break;
                case "swordSnowMachine":
                    UpdateSwordSnowMachine(dt);
                    break;
                case "iceSpikes":
                    UpdateIceSpikes(dt);
                    break;
                case "knightKick":
                    UpdateKnightKick(dt);
                    break;
                case "iceCurl":
                    UpdateIceCurl(dt);
                    break;
                case "iceFragment":
                    UpdateIceFragment(dt);
                    break;
                case "freezingBeam":
                    UpdateFreezingBeam(dt);
                    break;
                case "snowColumnMachine":
                    UpdateSnowColumnMachine(dt);
                    break;
            }

            if (!string.IsNullOrEmpty(_ultimateId))
            {
                ApplyUltimateFallSlow(dt);
            }
        }

        private void ApplyUltimateFallSlow(float dt)
        {
            var definition = UltimateCatalog.Get(_ultimateId);
            if (definition == null || !definition.SlowsFallInAir || IsOnFloor() || _hovering)
            {
                return;
            }

            // 角色主循环已经施加了完整重力；这里抵消约 65%，让蓄力/施法期间的下落更慢。
            if (Velocity.Y < 0f)
            {
                Velocity += Vector3.Up * Gravity * dt * 0.65f;
            }
        }

        /// <summary>被击飞/倒地时中断正在进行的必杀技；4P 冷冻冰雾例外。</summary>
        public void InterruptUltimateSkill(bool force)
        {
            if (string.IsNullOrEmpty(_ultimateId))
            {
                return;
            }

            if (_ultimateImmuneToInterrupt && !force)
            {
                return;
            }

            CancelUltimateState();
        }

        /// <summary>按优先级打断当前必杀技：大必杀技打断小必杀技，符卡打断正在释放的必杀技。</summary>
        private void PreemptCurrentUltimate(string replacement)
        {
            if (!IsUltimateActive)
            {
                return;
            }

            var oldId = _ultimateId;
            var oldSlot = _ultimateSlotIndex;
            CancelUltimateState();
            LogUltimateSmoke($"preempt {oldId} slot={oldSlot} with {replacement}");
        }

        private void CancelUltimateState()
        {
            var id = _ultimateId;
            if (id == "swordSnowMachine")
            {
                StopSwordMachinePose();
                StopSwordSpinVfx();
            }

            if (id == "snowColumnMachine" || _ultimateChargeLight != null)
            {
                ClearUltimateChargeLight();
            }

            if (id == "freezingMist")
            {
                StopFreezingMistAura();
            }

            if (id == "freezingBeam")
            {
                ClearFreezingBeamLock();
            }

            if (id == "knightKick")
            {
                StopKnightKickDive();
                StopKnightKickTrail();
            }

            Rotation = new Vector3(0f, _ultimateYawRestore, 0f);
            _ultimateId = string.Empty;
            _ultimateSlotIndex = -1;
            _ultimatePhase = 0;
            _ultimateTime = 0f;
            _ultimateImmuneToInterrupt = false;
            _snowColumnChargeRatio = 0f;
            _ultimateShotsRemaining = 0;
            _knightTarget = null;
            _knightDummyTarget = null;
            _knightSecondKick = false;
            _ultimateChargeFxTimer = 0f;
            _ultimateChargePulse = 0f;
        }

        private void FinishUltimateSkill()
        {
            var id = _ultimateId;
            LogUltimateSmoke($"finish {id}");
            if (id == "swordSnowMachine")
            {
                StopSwordMachinePose();
                StopSwordSpinVfx();
            }

            if (id == "snowColumnMachine" || _ultimateChargeLight != null)
            {
                ClearUltimateChargeLight();
            }

            if (id == "freezingMist")
            {
                StopFreezingMistAura();
            }

            if (id == "freezingBeam")
            {
                ClearFreezingBeamLock();
            }

            if (id == "knightKick")
            {
                _attackLock = Mathf.Min(_attackLock, 0.28f);
                StopKnightKickDive();
                StopKnightKickTrail();
            }

            Rotation = new Vector3(0f, _ultimateYawRestore, 0f);
            _ultimateId = string.Empty;
            _ultimateSlotIndex = -1;
            _ultimatePhase = 0;
            _ultimateTime = 0f;
            _ultimateImmuneToInterrupt = false;
            _snowColumnChargeRatio = 0f;
            _ultimateShotsRemaining = 0;
            _knightTarget = null;
            _knightDummyTarget = null;
            _knightSecondKick = false;
            _ultimateChargeFxTimer = 0f;
            _ultimateChargePulse = 0f;

            if (!IsDead && _stunPhase == 0 && !IsControlLocked)
            {
                PlayClip("Idle");
            }
        }

        /// <summary>开发调试：--small= / --big= / --power= / --ultimateSmoke。正常游戏不传这些参数。</summary>
        private void ApplyUltimateDebugArgs()
        {
            var state = GameState.Instance;
            var args = OS.GetCmdlineUserArgs();
            foreach (var arg in args)
            {
                if (arg.StartsWith("--small=") && state != null)
                {
                    state.SmallUltimate = UltimateCatalog.Normalize(arg.Substring("--small=".Length), UltimateSlot.Small);
                }
                else if (arg.StartsWith("--big=") && state != null)
                {
                    state.BigUltimate = UltimateCatalog.Normalize(arg.Substring("--big=".Length), UltimateSlot.Big);
                }
                else if (arg.StartsWith("--power=") && float.TryParse(arg.Substring("--power=".Length), out var power))
                {
                    Power = Mathf.Clamp(power, 0f, MaxPower);
                    OnPowerChanged?.Invoke(Power);
                }
                else if (arg == "--ultimateSmoke")
                {
                    _ultimateSmokeMode = true;
                }
            }

            if (_ultimateSmokeMode)
            {
                _ultimateSmokeTimer = 0.8f;
                _ultimateSmokeSlot = 0;
                GD.Print($"[UltimateSmoke] enabled small={SmallUltimateId} big={BigUltimateId} power={PowerLevel} controllable={IsControllable}");
            }
        }

        private void TickUltimateSmoke(float dt)
        {
            if (!_ultimateSmokeMode || !IsControllable)
            {
                return;
            }

            _ultimateSmokeTimer -= dt;
            if (_ultimateSmokeTimer > 0f || IsUltimateActive || _stunPhase != 0)
            {
                return;
            }

            _ultimateSmokeTimer = 1.25f;
            var slot = _ultimateSmokeSlot;
            _ultimateSmokeSlot = 1 - _ultimateSmokeSlot;
            TryUltimateSkill(slot);
        }

        private void LogUltimateSmoke(string message)
        {
            if (_ultimateSmokeMode)
            {
                GD.Print($"[UltimateSmoke] {message}");
            }
        }

        // ---------------------------------------------------------------- 目标/伤害

        private bool IsUltimateEnemy(PlayerController target)
        {
            return target != null && target != this && !target.IsDead && IsHostileTo(target);
        }

        private List<PlayerController> GetUltimateEnemyPlayers(Vector3 center, float radius, bool includeAllies = false)
        {
            var result = new List<PlayerController>();
            var seen = new HashSet<ulong>();
            foreach (var group in new[] { "player", "trainingDummy" })
            {
                foreach (var node in GetTree().GetNodesInGroup(group))
                {
                    if (node is not PlayerController target || target == null || target == this || target.IsDead)
                    {
                        continue;
                    }

                    if (!seen.Add(target.GetInstanceId()))
                    {
                        continue;
                    }

                    if (!includeAllies && !IsHostileTo(target))
                    {
                        continue;
                    }

                    if (!includeAllies && target.IsInvulnerable)
                    {
                        continue;
                    }

                    var distance = (target.GlobalPosition + Vector3.Up * 0.85f).DistanceTo(center);
                    if (distance <= radius)
                    {
                        result.Add(target);
                    }
                }
            }

            return result;
        }

        private List<TrainingDummy> GetUltimateDummies(Vector3 center, float radius)
        {
            var result = new List<TrainingDummy>();
            foreach (var node in GetTree().GetNodesInGroup("trainingDummy"))
            {
                if (node is TrainingDummy dummy && !dummy.IsDead)
                {
                    var distance = (dummy.GlobalPosition + Vector3.Up * 0.85f).DistanceTo(center);
                    if (distance <= radius)
                    {
                        result.Add(dummy);
                    }
                }
            }

            return result;
        }

        private void DamageUltimatePlayer(
            PlayerController target,
            float damage,
            Vector3 direction,
            float horizontalSpeed,
            float upwardSpeed,
            float stunTime = 1.6f,
            bool addPower = true)
        {
            if (target == null || !IsInstanceValid(target))
            {
                return;
            }

            var applied = target.ReceiveUltimateLaunch(damage, direction, horizontalSpeed, upwardSpeed, stunTime);
            if (applied)
            {
                LogUltimateSmoke($"hit {target.Name} damage={damage} ability={_ultimateId}");
                if (addPower && damage > 0f)
                {
                    AddPowerFromDamage(damage);
                }
            }
        }

        /// <summary>
        /// 必杀技通过此入口对任意玩家施加击飞/击倒；伤害为 0 时只击飞不扣血。
        /// 击飞方向由 direction 的水平分量决定，upwardSpeed 用于让目标落在冰刺等持续区域里。
        /// </summary>
        public bool ReceiveUltimateLaunch(
            float damage,
            Vector3 direction,
            float horizontalSpeed,
            float upwardSpeed,
            float stunTime = 1.8f)
        {
            if (IsDead || IsKnockdownInvulnerable || IsInvulnerable)
            {
                return false;
            }

            var flat = new Vector3(direction.X, 0f, direction.Z);
            if (flat.LengthSquared() < 0.0001f)
            {
                flat = Vector3.Back;
            }

            flat = flat.Normalized();
            TakeDamage(damage, GlobalPosition - flat, 0.5f, true, stunTime);

            if (_stunPhase == 1)
            {
                Velocity = flat * horizontalSpeed + Vector3.Up * upwardSpeed;
                _stunPhaseTimer = Mathf.Max(_stunPhaseTimer, KnockbackAnimTime);
            }

            return true;
        }

        private void DamageUltimateDummy(TrainingDummy dummy, float damage, bool addPower = true)
        {
            if (dummy == null || dummy.IsDead)
            {
                return;
            }

            dummy.TakeDamage(damage);
            LogUltimateSmoke($"hit {dummy.Name} damage={damage} ability={_ultimateId}");
            if (addPower && damage > 0f)
            {
                AddPowerFromDamage(damage);
            }
        }

        /// <summary>
        /// 冷冻光束每段判定：对射线柱胶囊内所有敌方玩家/木桩造成一次持续伤害，并返回命中数量。
        /// 只命中敌方与木桩，不伤害友军；光束本身不停止，由弹体按命中数量缩短长度。
        /// </summary>
        public int ApplyFreezingBeamTick(Vector3 tail, Vector3 head, float radius, float damage)
        {
            const float targetRadius = 0.34f;
            var route = head - tail;
            var routeLengthSquared = route.LengthSquared();
            var seen = new HashSet<ulong>();
            var hitCount = 0;

            foreach (var group in new[] { "player", "trainingDummy" })
            {
                foreach (var node in GetTree().GetNodesInGroup(group))
                {
                    if (node is PlayerController target)
                    {
                        if (target == null || target == this || target.IsDead || target.IsInvulnerable
                            || target.IsKnockdownInvulnerable || !IsHostileTo(target)
                            || !seen.Add(target.GetInstanceId()))
                        {
                            continue;
                        }

                        if (!IsPointInBeamSegment(target.GlobalPosition + Vector3.Up * 0.85f, tail, head, route, routeLengthSquared, radius + targetRadius))
                        {
                            continue;
                        }

                        target.TakeDamage(damage, GlobalPosition, 0f);
                        if (damage > 0f)
                        {
                            AddPowerFromDamage(damage);
                        }

                        hitCount++;
                    }
                    else if (node is TrainingDummy dummy)
                    {
                        if (dummy == null || dummy.IsDead || !seen.Add(dummy.GetInstanceId()))
                        {
                            continue;
                        }

                        if (!IsPointInBeamSegment(dummy.GlobalPosition + Vector3.Up * 0.85f, tail, head, route, routeLengthSquared, radius + targetRadius))
                        {
                            continue;
                        }

                        dummy.TakeDamage(damage);
                        if (damage > 0f)
                        {
                            AddPowerFromDamage(damage);
                        }

                        hitCount++;
                    }
                }
            }

            return hitCount;
        }

        private static bool IsPointInBeamSegment(
            Vector3 point,
            Vector3 tail,
            Vector3 head,
            Vector3 route,
            float routeLengthSquared,
            float radius)
        {
            var closest = tail;
            if (routeLengthSquared > 0.0001f)
            {
                var t = Mathf.Clamp((point - tail).Dot(route) / routeLengthSquared, 0f, 1f);
                closest = tail + route * t;
            }

            var combinedRadius = radius;
            return point.DistanceSquaredTo(closest) <= combinedRadius * combinedRadius;
        }

        /// <summary>没有目标时也会播放的落地冲击（骑士踢收尾）。</summary>
        private void SpawnUltimateImpact(Vector3 position, float scale, string vfxPath = "res://scenes/vfx/snowEffect/snowExplosion.tscn")
        {
            SpawnUltimateVfx(vfxPath, position, scale);
        }

        // ---------------------------------------------------------------- 通用特效/音频

        private Node3D? SpawnUltimateVfx(string path, Vector3 position, float scale = 1f, float yaw = 0f)
        {
            var scene = GD.Load<PackedScene>(path);
            if (scene == null)
            {
                return null;
            }

            var holder = new Node3D { Name = "UltimateVfx" };
            GetParent().AddChild(holder);
            holder.GlobalPosition = position;
            holder.Rotation = new Vector3(0f, yaw, 0f);
            holder.Scale = Vector3.One * Mathf.Max(0.05f, scale);

            var effect = scene.Instantiate<Node3D>();
            holder.AddChild(effect);
            effect.TreeExiting += () =>
            {
                if (IsInstanceValid(holder))
                {
                    holder.QueueFree();
                }
            };
            return holder;
        }

        private void PlayUltimateSfx(string path, float volumeDb = 0f, float unitSize = 8f, float maxDistance = 40f)
        {
            var stream = GD.Load<AudioStream>(path);
            if (stream == null)
            {
                return;
            }

            var player = new AudioStreamPlayer3D
            {
                Name = "UltimateSfx",
                Bus = "SFX",
                Stream = stream,
                UnitSize = unitSize,
                MaxDistance = maxDistance,
                VolumeDb = volumeDb,
            };
            AddChild(player);
            player.Play();
            player.Finished += () => { if (IsInstanceValid(player)) player.QueueFree(); };
        }

        private void EnsureUltimateChargeLight()
        {
            if (_ultimateChargeLight != null && IsInstanceValid(_ultimateChargeLight))
            {
                return;
            }

            _ultimateChargeLight = new OmniLight3D
            {
                Name = "UltimateChargeLight",
                LightColor = new Color(0.55f, 0.83f, 1f),
                LightEnergy = 0.2f,
                OmniRange = 2.8f,
                OmniAttenuation = 1.4f,
                ShadowEnabled = false,
                Position = new Vector3(0f, 1.15f, 0f),
            };
            AddChild(_ultimateChargeLight);
        }

        private void ClearUltimateChargeLight()
        {
            if (_ultimateChargeLight != null && IsInstanceValid(_ultimateChargeLight))
            {
                _ultimateChargeLight.QueueFree();
            }

            _ultimateChargeLight = null;
        }

        private void UpdateUltimateChargeLight(float ratio)
        {
            if (_ultimateChargeLight == null || !IsInstanceValid(_ultimateChargeLight))
            {
                return;
            }

            _ultimateChargeLight.LightEnergy = Mathf.Lerp(0.2f, 2.2f, ratio);
            _ultimateChargeLight.OmniRange = Mathf.Lerp(2.4f, 4.2f, ratio);
        }

    }
}
