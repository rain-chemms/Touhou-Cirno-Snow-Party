using Godot;
using CirnoSnowParty.Core;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>玩家角色：CharacterBody3D 物理，移动/跳跃/悬浮/翻滚/潜行/攻击与相机跟随。</summary>
    public partial class PlayerController : CharacterBody3D
    {
        [Export] public float MoveSpeed { get; set; } = 5.5f;
        [Export] public float SneakSpeed { get; set; } = 1.3f;
        [Export] public float MoveAcceleration { get; set; } = 45f;
        [Export] public float MoveFriction { get; set; } = 60f;
        [Export] public float SneakAnimSpeed { get; set; } = 1f;
        // 重力为 18，设计基础跳跃高度约 1.5m：sqrt(2 * 18 * 1.5) ≈ 7.35。
        [Export] public float JumpVelocity { get; set; } = 7.35f;
        [Export] public float Gravity { get; set; } = 18f;
        [Export] public float HoverGravityScale { get; set; } = 0.25f;
        [Export] public float HoverManaPerSecond { get; set; } = 14f;
        [Export] public float RollDistance { get; set; } = 3.4f;
        [Export] public float RollTime { get; set; } = 0.38f;
        [Export] public float RollRecoveryTime { get; set; } = 0.55f;
        [Export] public float RollRecoverySpeedScale { get; set; } = 0.35f;
        [Export] public float ShootCooldown { get; set; } = 0.28f;
        [Export] public float AttackLockTime { get; set; } = 0.55f;
        [Export] public float ChargeTime { get; set; } = 0.73f;   // 蓄力满所需时间
        [Export(PropertyHint.Range, "0,1,0.01")] public float ChargeHoldRatio { get; set; } = 0.55f;
        [Export(PropertyHint.Range, "0,1,0.01")] public float ChargeMoveSpeedScale { get; set; } = 0.12f;
        [Export] public float MissileManaCost { get; set; } = 25f;
        [Export] public float MeleeDamage { get; set; } = 18f;
        [Export] public float MeleeRange { get; set; } = 2.2f;
        [Export] public float AttackMoveSpeedScale { get; set; } = 0.12f;   // 攻击时移速（顿挫感）
        [Export] public float AimOffsetMax { get; set; } = 3.2f;
        [Export] public float AimYawMax { get; set; } = 2.0f;
        [Export] public float AimPitchMax { get; set; } = 1.2f;
        [Export] public float AimOffsetSmooth { get; set; } = 8f;
        [Export] public float MaxHealth { get; set; } = 100f;
        [Export] public float MaxMana { get; set; } = 100f;
        [Export] public float MaxStamina { get; set; } = 100f;

        /// <summary>普通状态的球形P点拾取半径（米）。</summary>
        [Export] public float PickupRadius { get; set; } = 1.2f;

        /// <summary>潜行状态的球形P点拾取半径（米）。</summary>
        [Export] public float SneakPickupRadius { get; set; } = 2.2f;

        public const float MaxPower = 4f;
        public const float PowerOverflowLimit = 5f;
        public const float PowerPerDamage = 0.01f;
        [Export] public NodePath CameraPath { get; set; } = new NodePath("../Camera3D");

        /// <summary>是否为可操控角色。训练人偶设为 false：外观/动画/碰撞/受击盒与玩家相同，但不读取输入、不控制相机。</summary>
        [Export] public bool IsControllable { get; set; } = true;

        /// <summary>是否为训练室里的木桩式琪露诺人偶（脚下圈固定为敌人红色）。</summary>
        [Export] public bool IsTrainingDummy { get; set; } = false;

        /// <summary>符卡播报使用的角色立绘 id；对应 gameAsset/textures/characterSprite/&lt;id&gt;.png 或 &lt;id&gt;SpellCutin.png。</summary>
        [Export] public string CharacterSpriteId { get; set; } = "cirno";

        /// <summary>角色所在阵营：0 = 我方，1 = 敌方。用于远程角色脚下圈的红/蓝白判断。</summary>
        [Export] public int TeamSide { get; set; } = 0;

        /// <summary>
        /// 是否为敌对玩家：正常按 TeamSide 判断；训练室里的训练 Bot
        /// （IsTrainingDummy）与可操控角色始终互为敌方，不受 TeamSide 影响。
        /// </summary>
        public bool IsHostileTo(PlayerController other)
        {
            return other != null && other != this
                && (IsTrainingDummy || other.IsTrainingDummy || other.TeamSide != TeamSide);
        }

        public float Health { get; private set; }
        public float Mana { get; private set; } = 100f;
        public float Stamina { get; private set; } = 100f;

        /// <summary>P点：符卡蓄能资源。可临时高于4.00，到达5.00时回到4.00并给予一个道具。</summary>
        public float Power { get; private set; }

        /// <summary>P点整数威力等级（0~4）。后续符卡/弹幕可按此等级做逐级强化。</summary>
        public int PowerLevel => Mathf.Clamp(Mathf.FloorToInt(Power + 0.0001f), 0, 4);

        /// <summary>当前携带符卡的P点威力倍率；供已实现的符卡效果读取。</summary>
        public float SpellPowerMultiplier => 1f + PowerLevel * 0.25f;

        /// <summary>本次符卡释放时锁定的P点等级（消耗P点前），供弹幕/效果按等级逐级强化。</summary>
        public int LastSpellCastPowerLevel { get; private set; }
        public float LastSpellCastPowerMultiplier => 1f + LastSpellCastPowerLevel * 0.25f;

        private int _spellIndex;

        public int CurrentSpellIndex
        {
            get
            {
                var count = GameState.Instance?.Spells?.Length ?? 0;
                return count > 0 ? Mathf.PosMod(_spellIndex, count) : 0;
            }
        }

        /// <summary>每次按下切换符卡都会递增，HUD用它在按下瞬间播放轮盘转动。</summary>
        public int SpellSwitchSerial { get; private set; }

        /// <summary>符卡成功开始释放时递增，供 Bot 判断一次释放是否真正发生。</summary>
        public int SpellCastSerial { get; private set; }

        public int LastSpellSwitchDirection { get; private set; } = 1;

        public string CurrentSpellId
        {
            get
            {
                if (_botActive && !string.IsNullOrEmpty(_botSpell))
                {
                    return _botSpell;
                }

                var spells = GameState.Instance?.Spells;
                return spells is { Length: > 0 } ? spells[CurrentSpellIndex] : string.Empty;
            }
        }

        public float CurrentSpellPowerCost
        {
            get
            {
                var spellId = CurrentSpellId;
                return string.IsNullOrEmpty(spellId) ? 0f : GetSpellPowerCost(spellId);
            }
        }

        /// <summary>当前符卡在六格轮盘中的实际位置（跳过空位）。</summary>
        public int CurrentSpellSlotIndex
        {
            get
            {
                var slots = GameState.Instance?.SpellSlots;
                if (slots is { Length: > 0 })
                {
                    var wanted = CurrentSpellIndex;
                    var seen = 0;
                    for (var i = 0; i < slots.Length; i++)
                    {
                        if (string.IsNullOrEmpty(slots[i]))
                        {
                            continue;
                        }

                        if (seen == wanted)
                        {
                            return i;
                        }

                        seen++;
                    }
                }

                return Mathf.PosMod(CurrentSpellIndex, 6);
            }
        }

        /// <summary>切换当前符卡（Ctrl切换符卡），并递增序号让 HUD 对齐轮盘指针。</summary>
        public void SwitchSpell(int direction = 1)
        {
            var spells = GameState.Instance?.Spells;
            if (spells is { Length: > 0 })
            {
                _spellIndex = Mathf.PosMod(_spellIndex + direction, spells.Length);
            }

            LastSpellSwitchDirection = direction >= 0 ? 1 : -1;
            SpellSwitchSerial++;
            OnSpellSwitched?.Invoke(LastSpellSwitchDirection);
        }

        /// <summary>P点拾取球心：角色身体中心。</summary>
        public Vector3 PickupCenter => GlobalPosition + Vector3.Up * 1.0f;

        /// <summary>当前球形P点拾取半径；潜行时扩大。</summary>
        public float CurrentPickupRadius => IsControllable && Input.IsActionPressed("sneak")
            ? SneakPickupRadius
            : PickupRadius;

        public static float GetSpellPowerCost(string spellId) => spellId switch
        {
            "iceShardBurst" => 2f,
            "perfectFreeze" => 3f,
            _ => 1f,
        };
        /// <summary>倒地/起身保护期间：完全无敌，且子弹不会命中。</summary>
        public bool IsKnockdownInvulnerable => !IsDead &&
            (_stunPhase == 3 || (_stunPhase == 1 && IsOnFloor() && Velocity.Y <= 0.1f));

        public bool IsInvulnerable => _rollTimer > 0f || IsKnockdownInvulnerable;
        public bool IsDazed => _stunPhase == 2;
        public bool IsSneaking => IsControllable && Input.IsActionPressed("sneak");
        public bool IsCastingPerfectFreeze => _perfectFreezeSpell != null && IsInstanceValid(_perfectFreezeSpell);

        /// <summary>最近一次开始释放的符卡 id，供 HUD 选择该符卡对应的头像机位。</summary>
        public string CurrentSpellCastId => _currentSpellCastId;

        /// <summary>符卡释放动作是否仍在进行。完美冻结以符卡节点为准，其他符卡按施法后摇锁定时间判断。</summary>
        public bool IsSpellActionActive
        {
            get
            {
                if (string.IsNullOrEmpty(_currentSpellCastId))
                {
                    return false;
                }

                return _currentSpellCastId == "perfectFreeze"
                    ? _perfectFreezeSpell != null && IsInstanceValid(_perfectFreezeSpell)
                    : _attackLock > 0f && _lastActionId == "spell";
            }
        }

        public bool IsRolling => _rollTimer > 0f;
        public bool IsHovering => _hovering;
        public bool IsCharging => _charging;
        public bool IsMeleeCharging => _meleeCharging;
        public bool IsMeleeAttacking => _meleeTimer > 0f;
        public float MeleeChargeRatio => _meleeCharging
            ? Mathf.Clamp(_meleeChargeTimer / Mathf.Max(MeleeChargeTime, 0.05f), 0f, 1f)
            : 0f;
        public float ItemCharges { get; private set; } = 3f;

        /// <summary>当前水平速度，用于把冰壶按角色速度甩出。</summary>
        public float HorizontalSpeed => new Vector2(Velocity.X, Velocity.Z).Length();

        /// <summary>是否正带着一个已停止的冰壶。</summary>
        public bool IsCarryingCurlingStone => GetCarriedCurlingStone() != null;

        /// <summary>
        /// 只有正在地面移动、且没有进行任何非移动操作时才能顺手带起冰壶。
        /// 跳跃、翻滚本身算移动，携带中可以继续使用；攻击/技能/符卡/道具会让冰壶脱手。
        /// </summary>
        public bool CanPickUpCurlingStone
        {
            get
            {
                if (IsDead || IsControlLocked || IsLightHitStun || _stunPhase != 0)
                {
                    return false;
                }

                if (_hitLockTimer > 0f || _attackLock > 0f || _rollTimer > 0f)
                {
                    return false;
                }

                if (_charging || _meleeCharging || IsUltimateActive || IsSpellActionActive
                    || _perfectFreezeSpell != null)
                {
                    return false;
                }

                if (_frostRay != null && _frostRay.State != FrostRay.RayState.Idle
                    && _frostRay.State != FrostRay.RayState.Cooldown)
                {
                    return false;
                }

                if (!IsOnFloor() || HorizontalSpeed < CurlingStonePickupMinSpeed)
                {
                    return false;
                }

                return GetCarriedCurlingStone() == null && !_curlingStoneReleaseQueued;
            }
        }

        private const float CurlingStonePickupMinSpeed = 0.55f;
        // 站立时使用操作也至少给一个脱手初速，跑动时则以当前水平速度为准。
        private const float CurlingStoneMinReleaseSpeed = 2.5f;

        private UltimateIceCurlStone? _carriedCurlingStone;
        private bool _curlingStoneReleaseQueued;
        private Vector3 _queuedCurlingStoneDirection;
        private float _queuedCurlingStoneSpeed;

        private Vector3 FacingDirectionFlat => new Vector3(Mathf.Sin(Rotation.Y), 0f, Mathf.Cos(Rotation.Y));

        private UltimateIceCurlStone? GetCarriedCurlingStone()
        {
            if (_carriedCurlingStone == null)
            {
                return null;
            }

            if (!IsInstanceValid(_carriedCurlingStone) || !_carriedCurlingStone.IsCarriedBy(this))
            {
                _carriedCurlingStone = null;
                _curlingStoneReleaseQueued = false;
                return null;
            }

            return _carriedCurlingStone;
        }

        internal bool TryPickUpCurlingStone(UltimateIceCurlStone stone)
        {
            if (stone == null || !IsInstanceValid(stone) || !CanPickUpCurlingStone)
            {
                return false;
            }

            if (GetCarriedCurlingStone() != null)
            {
                return false;
            }

            if (!stone.BeginCarry(this))
            {
                return false;
            }

            _carriedCurlingStone = stone;
            return true;
        }

        internal void NotifyCurlingStoneCarryEnded(UltimateIceCurlStone stone)
        {
            if (_carriedCurlingStone != stone)
            {
                return;
            }

            _carriedCurlingStone = null;
            _curlingStoneReleaseQueued = false;
        }

        /// <summary>非移动操作输入时调用：记下启动操作瞬间的速度/朝向，并在本帧结束后脱手。</summary>
        private void ScheduleCurlingStoneReleaseForAction()
        {
            if (GetCarriedCurlingStone() == null)
            {
                _curlingStoneReleaseQueued = false;
                return;
            }

            if (_curlingStoneReleaseQueued)
            {
                return;
            }

            _curlingStoneReleaseQueued = true;
            _queuedCurlingStoneDirection = FacingDirectionFlat;
            _queuedCurlingStoneSpeed = Mathf.Max(HorizontalSpeed, CurlingStoneMinReleaseSpeed);
        }

        private void FinalizeQueuedCurlingStoneRelease()
        {
            if (!_curlingStoneReleaseQueued)
            {
                return;
            }

            var direction = _queuedCurlingStoneDirection;
            var speed = _queuedCurlingStoneSpeed;
            _curlingStoneReleaseQueued = false;
            var stone = GetCarriedCurlingStone();
            if (stone == null)
            {
                return;
            }

            _carriedCurlingStone = null;
            stone.ReleaseFromCarry(direction, speed);
        }

        /// <summary>被击飞/击倒/强制浮空时立刻脱手，使用受击前的水平速度，不随受击位移。</summary>
        private void ReleaseCarriedCurlingStoneForKnockback()
        {
            var stone = GetCarriedCurlingStone();
            if (stone == null)
            {
                _curlingStoneReleaseQueued = false;
                return;
            }

            var direction = _curlingStoneReleaseQueued ? _queuedCurlingStoneDirection : FacingDirectionFlat;
            var speed = _curlingStoneReleaseQueued
                ? _queuedCurlingStoneSpeed
                : Mathf.Max(HorizontalSpeed, CurlingStoneMinReleaseSpeed);
            _curlingStoneReleaseQueued = false;
            _carriedCurlingStone = null;
            stone.ReleaseFromCarry(direction, speed);
        }

        private const float ClipBlend = 0.28f;

        private AnimationPlayer _anims;
        private AnimationPlayer _lowerAnims;
        private PerfectFreezeSpell _perfectFreezeSpell;
        private PerfectFreezeArmPose _perfectFreezePose;
        private PerfectFreezeIkuPose _perfectFreezeIkuPose;
        private Node3D _perfectFreezeVisual;
        private Vector3 _perfectFreezeVisualRestRotation;
        private Tween _perfectFreezeSpinTween;
        private BoneSway _chargeSway;
        private MeleeRangeIndicator _meleeRange;
        private FrostRay _frostRay;
        private bool _frostFiringAnim;
        private static float _frostFreezeRatio = 0.62f;
        private static bool _frostFreezeLoaded;

        /// <summary>从配置读取该角色该武器的开火定格比例（0~1）。</summary>
        private static void EnsureFrostFreezeRatio()
        {
            if (_frostFreezeLoaded)
            {
                return;
            }

            _frostFreezeLoaded = true;

            using var file = FileAccess.Open("res://data/config/weaponAnimation.json", FileAccess.ModeFlags.Read);
            if (file == null)
            {
                return;
            }

            var json = new Json();
            if (json.Parse(file.GetAsText()) != Error.Ok)
            {
                return;
            }

            var root = json.Data.AsGodotDictionary();
            if (!root.TryGetValue("characters", out var charsVariant))
            {
                return;
            }

            var chars = charsVariant.AsGodotDictionary();
            if (!chars.TryGetValue("cirno", out var cirnoVariant))
            {
                return;
            }

            var cirno = cirnoVariant.AsGodotDictionary();
            if (!cirno.TryGetValue("frostRay", out var weaponVariant))
            {
                return;
            }

            var weapon = weaponVariant.AsGodotDictionary();
            if (weapon.TryGetValue("freezeRatio", out var ratioVariant))
            {
                _frostFreezeRatio = Mathf.Clamp((float)ratioVariant.AsDouble(), 0.05f, 1f);
            }
        }
        private float _previewOffsetSmooth;
        private readonly System.Collections.Generic.Dictionary<string, string> _filteredClips = new();
        private Camera3D _camera;
        private CharacterRing _characterRing;

        private bool _botActive;
        private Vector2 _botMoveInput;
        private bool _botJumpHeld;
        private bool _botJumpQueued;
        private bool _botAttackHeld;
        private bool _botMeleeHeld;
        private Vector3 _botAimPoint;
        private string _botRangedWeapon = string.Empty;
        private string _botMeleeWeapon = string.Empty;
        private string _botSpell = string.Empty;
        private Vector3 _homePosition;
        private float _homeYaw;

        private float _hitLockTimer;
        private int _stunPhase;          // 0 无 / 1 击飞 / 2 眩晕 / 3 起身
        private float _stunPhaseTimer;
        private float _stunTimer;
        private bool _revivePending;
        private float _frostSuspensionTimer;
        private Vector3 _frostSuspensionPoint;
        private bool _frostSuspensionActive;
        private const float HitLockTime = 0.3f;
        private const float KnockbackAnimTime = 1.6f;
        private const float GetUpAnimTime = 0.6667f;

        // 普通受击（轻击硬直）不封锁移动/跳跃/攻击输入，只保留动画硬直与减速
        private bool IsControlLocked => _stunPhase > 0;
        private bool IsLightHitStun => _hitLockTimer > 0f && _stunPhase == 0;
        private const float LightHitMoveSpeedScale = 0.35f;
        private const float LightHitJumpHeightScale = 0.7f;
        public bool IsDead => Health <= 0f;

        /// <summary>人偶 Bot 是否可以下达输入（未死亡、未处于受击硬直/眩晕）。</summary>
        public bool CanUseBotInput => _botActive && !IsControlLocked && !IsDead;

        /// <summary>Bot 当前是否可以开始一次翻滚（不死、不在硬直、不已在翻滚、不被极光锁定）。</summary>
        public bool CanBotRoll => CanUseBotInput && _rollTimer <= 0f && !(_frostRay?.IsLocked ?? false);

        /// <summary>启用/关闭虚拟输入。Bot 与玩家共用同一套移动、蓄力、射击、近战与取消链逻辑。</summary>
        public void SetBotControl(bool enabled)
        {
            _botActive = enabled;
            if (!enabled)
            {
                _botMoveInput = Vector2.Zero;
                _botJumpHeld = false;
                _botJumpQueued = false;
                _botAttackHeld = false;
                _botMeleeHeld = false;
            }
        }

        /// <summary>获得P点；超过4.00会继续累计，到达5.00时扣回4.00并转化为一个道具。</summary>
        public void AddPower(float amount)
        {
            if (amount <= 0f)
            {
                return;
            }

            Power = Mathf.Min(Power + amount, PowerOverflowLimit);
            if (Power >= PowerOverflowLimit - 0.0001f)
            {
                Power = MaxPower;
                ItemCharges = Mathf.Min(ItemCharges + 1f, 99f);
                OnItemGranted?.Invoke();
            }

            OnPowerChanged?.Invoke(Power);
        }

        /// <summary>造成的实际伤害按比例转化为P点。</summary>
        public void AddPowerFromDamage(float damageDealt)
        {
            if (damageDealt > 0f)
            {
                AddPower(damageDealt * PowerPerDamage);
            }
        }

        /// <summary>尝试消耗P点，成功返回 true。</summary>
        public bool SpendPower(float amount)
        {
            if (amount <= 0f)
            {
                return true;
            }

            if (Power + 0.0001f < amount)
            {
                return false;
            }

            Power = Mathf.Max(0f, Power - amount);
            OnPowerChanged?.Invoke(Power);
            return true;
        }

        /// <summary>
        /// 被击倒时损失P点（高于3.00损失2.00，否则1.00，角色自身P点最低为0.00），
        /// 但爆出的3D P点总量至少为1.00P；即使角色P点不足1.00也会爆出至少1.00P。
        /// </summary>
        private void LosePowerOnKnockdown()
        {
            var dropAmount = Power > 3f ? 2f : 1f;
            Power = Mathf.Max(0f, Power - dropAmount);
            OnPowerChanged?.Invoke(Power);
            SpawnPowerDrops(dropAmount);
        }

        /// <summary>把损失的P点随机拆成4~9个、每个数值随机的3D P点并爆出。</summary>
        private void SpawnPowerDrops(float totalLoss)
        {
            var count = GD.RandRange(4, 9);
            var weights = new float[count];
            var totalWeight = 0f;

            for (var i = 0; i < count; i++)
            {
                weights[i] = (float)GD.RandRange(0.55, 1.0);
                totalWeight += weights[i];
            }

            var remaining = totalLoss;
            for (var i = 0; i < count; i++)
            {
                var amount = i == count - 1 ? remaining : totalLoss * weights[i] / totalWeight;
                amount = Mathf.Min(amount, remaining);
                remaining = Mathf.Max(0f, remaining - amount);

                if (amount > 0.0001f)
                {
                    PowerPickup3D.Spawn(this, amount);
                }
            }
        }

        public void BotSetMoveInput(Vector2 input)
        {
            _botMoveInput = input.LimitLength(1f);
        }

        public void BotSetJumpHeld(bool held)
        {
            _botJumpHeld = held;
        }

        public void BotRequestJump()
        {
            _botJumpQueued = true;
        }

        /// <summary>Bot 请求翻滚（用于躲避子弹），方向为世界坐标的 XZ 向量；成功启动返回 true。</summary>
        public bool BotRequestRoll(Vector2 direction)
        {
            if (!CanBotRoll)
            {
                return false;
            }

            var worldDirection = new Vector3(direction.X, 0f, direction.Y);
            if (worldDirection.LengthSquared() < 0.01f)
            {
                return false;
            }

            _frostRay?.CancelFire();
            StartRoll(worldDirection);
            return true;
        }

        /// <summary>Bot 关闭蓄力时直接进行一次普通远程射击。</summary>
        public void BotFireRanged()
        {
            if (!CanUseBotInput)
            {
                return;
            }

            Shoot(0f);
        }

        /// <summary>取消 Bot 当前正在进行的远程/近战蓄力（不触发攻击）。</summary>
        public void CancelBotCharge()
        {
            if (!_botActive)
            {
                return;
            }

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
        }

        public void BotSetAimPoint(Vector3 point)
        {
            _botAimPoint = point;
        }

        /// <summary>左键：按住蓄力，松开按蓄力比例射击/发射导弹。</summary>
        public void BotSetAttackHeld(bool held)
        {
            _botAttackHeld = held;
        }

        /// <summary>右键：按住蓄力，松开挥砍（蓄满释放剑气）。</summary>
        public void BotSetMeleeHeld(bool held)
        {
            _botMeleeHeld = held;
        }

        public void BotSetLoadout(string rangedId, string meleeId, string spellId)
        {
            _botRangedWeapon = rangedId ?? string.Empty;
            _botMeleeWeapon = meleeId ?? string.Empty;
            _botSpell = spellId ?? string.Empty;
            SyncBotFrostRay();
        }

        /// <summary>设置 Bot 下一次尝试释放的符卡，不改变武器。</summary>
        public void BotSetSpell(string spellId)
        {
            _botSpell = spellId ?? string.Empty;
        }

        /// <summary>Bot 尝试释放指定符卡，返回是否成功开始施法。</summary>
        public bool BotTrySpell(string spellId)
        {
            if (!CanUseBotInput || string.IsNullOrEmpty(spellId) || spellId == "none")
            {
                return false;
            }

            if (_perfectFreezeSpell != null)
            {
                return false;
            }

            if (Power + 0.0001f < GetSpellPowerCost(spellId))
            {
                return false;
            }

            if (spellId == "perfectFreeze" && _rollTimer > 0f)
            {
                return false;
            }

            var serialBefore = SpellCastSerial;
            BotSetSpell(spellId);
            TrySpell();
            return SpellCastSerial != serialBefore;
        }

        /// <summary>人偶装备/卸下冰冻射线时创建或移除 FrostRay 子节点。</summary>
        private void SyncBotFrostRay()
        {
            if (!_botActive || IsControllable)
            {
                return;
            }

            if (_botRangedWeapon == "frostRay")
            {
                if (_frostRay == null)
                {
                    _frostRay = new FrostRay { Name = "FrostRay" };
                    AddChild(_frostRay);
                }
            }
            else if (_frostRay != null)
            {
                _frostRay.QueueFree();
                _frostRay = null;
            }
        }

        /// <summary>归位：回到初始位置/朝向，回满状态并清除受击、蓄力、翻滚。</summary>
        public void ResetToHome()
        {
            ReleaseCarriedCurlingStoneForKnockback();
            GlobalPosition = _homePosition;
            GlobalRotation = new Vector3(0f, _homeYaw, 0f);
            Velocity = Vector3.Zero;
            Health = MaxHealth;
            Mana = MaxMana;
            Stamina = MaxStamina;
            Power = 0f;
            OnPowerChanged?.Invoke(0f);
            _stunPhase = 0;
            _stunPhaseTimer = 0f;
            _stunTimer = 0f;
            _revivePending = false;
            _frostSuspensionActive = false;
            _frostSuspensionTimer = 0f;
            _hitLockTimer = 0f;
            _attackLock = 0f;
            _cooldown = 0f;
            _rollTimer = 0f;
            _rollDistanceLeft = 0f;
            _rollRecovery = 0f;
            _speedScale = 1f;
            _meleeTimer = 0f;
            _currentSpellCastId = string.Empty;
            StopPerfectFreeze(true);
            CancelHitInterruptedStates();
            CancelUltimateState();
            _iceSpikeFieldActive = false;
            FreeIceSpikeHitbox();
            GlobalRotation = new Vector3(0f, _homeYaw, 0f);

            if (_botActive)
            {
                _botMoveInput = Vector2.Zero;
                _botJumpHeld = false;
                _botJumpQueued = false;
                _botAttackHeld = false;
                _botMeleeHeld = false;
            }

            _currentClip = string.Empty;
            PlayClipForce("Idle");
        }
        private PackedScene _snowballScene;
        private TextureRect _reticle;
        private Tween _reticleTween;
        private ChargeRing _rangedRing;
        private ChargeRing _meleeRing;
        private float _chargeTimer;
        private bool _meleeCharging;
        private float _meleeChargeTimer;
        [Export] public float FrostAimFaceSpeed { get; set; } = 4f;   // 开火时角色转向瞄准方向的速度（弧度/秒）
        [Export] public float MeleeChargeTime { get; set; } = 0.55f;   // 雪剑蓄力所需时间
        [Export] public float MeleeChargeThreshold { get; set; } = 0.6f;
        private bool _charging;
        private PackedScene _missileScene;
        private int _reticleState = -1;   // -1 未初始化, 0 空瞄, 1 身体, 2 头部
        private Node3D _swordPivot;
        private Node3D _swordModel;
        private bool _swinging;
        private float _lungeTimer;
        private bool _heavyLunge;
        private Vector3 _lungeDir;
        [Export] public float LungeSpeed { get; set; } = 9f;      // 挥砍前冲速度
        [Export] public float LungeTime { get; set; } = 0.14f;    // 前冲持续
        private bool _swordOut;
        private SwordSlashArc _activeSlash;
        private float _swordIdleT;
        private float _swordYaw;
        private float _swordPitch;
        private bool _swordPoseInit;
        private Tween? _swordVisibilityTween;
        private Tween? _swordSwingTween;
        private Tween? _swordLungeStartTween;
        private Tween? _swordSlashSpawnTween;
        private Vector3 _swordHomePos = new Vector3(0f, 1.02f, 0f);   // 圆心（胸口）
        private System.Collections.Generic.List<CpuParticles3D> _rollMistGroup;
        private AudioStreamPlayer3D _jumpSfx;
        private AudioStreamPlayer3D _doubleJumpSfx;
        private AudioStreamPlayer3D _hoverSfx;
        private AudioStreamPlayer3D _throwSfx;
        private AudioStreamPlayer3D _missileThrowSfx;
        private AudioStreamPlayer3D _missileBlastSfx;
        private AudioStreamPlayer3D _swordSlashSfx1;
        private AudioStreamPlayer3D _swordSlashSfx2;
        private AudioStreamPlayer3D _swordDashSfx1;
        private AudioStreamPlayer3D _swordDashSfx2;
        private AudioStreamPlayer3D _swordHitSfx;
        private AudioStreamPlayer3D _swordWaveSfx;
        private readonly System.Collections.Generic.List<AudioStreamPlayer3D> _footstepPool = new();
        private AudioStream[] _footstepSounds;
        private int _footstepIndex;
        private float _lastFootNorm = -1f;
        private string _lastFootClip = "";

        /// <summary>跑步循环动画名。</summary>
        [Export] public string RunClipName { get; set; } = "Run";

        /// <summary>落脚帧（0~1 归一化，可按角色动画调整）。</summary>
        [Export] public Godot.Collections.Array<float> RunFootstepTimes { get; set; } = new() { 0.08f, 0.55f };
        private Tween _hoverSfxTween;
        private CpuParticles3D _runMist;
        private readonly System.Collections.Generic.List<CpuParticles3D> _hoverWindGroup = new();
        private readonly System.Collections.Generic.List<int> _hoverWindTierIndices = new();
        private CpuParticles3D _hoverSpark;
        private bool _hoverWindActive;
        private float _hoverTurn;
        private float _hoverLastYaw;
        private Vector3 _cameraOffset;
        private Vector3 _cameraBaseRotation;
        private Vector2 _aimRotOffset;
        private Vector3 _aimOffset;
        private string _currentClip = "";

        private int _jumpsUsed;
        private bool _hovering;
        private bool _hoverBlocked;
        private float _rollTimer;
        private float _rollDistanceLeft;
        private float _rollRecovery;
        private float _speedScale = 1f;
        private float _rollAnimSpeed = 1f;
        private Vector3 _rollDirection;
        private float _attackLock;
        private string _lastActionId = "";
        private float _cooldown;
        private float _meleeTimer;
        private string _currentSpellCastId = string.Empty;
        private float _rangedAnimLength = 0.5f;
        private float _meleeAnimLength = 0.5f;

        public override void _Ready()
        {
            CirnoSnowParty.Core.AudioBusSetup.EnsureBuses();
            InputBindings.EnsureDefaults();
            if (IsControllable)
            {
                AddToGroup("player");
            }
            else if (IsTrainingDummy)
            {
                AddToGroup("trainingDummy");
            }
            Health = MaxHealth;
            _homePosition = GlobalPosition;
            _homeYaw = Rotation.Y;

            _anims = FindChild("AnimationPlayer", true, false) as AnimationPlayer;
            _perfectFreezeVisual = GetNodeOrNull<Node3D>("Model");
            if (_perfectFreezeVisual != null)
            {
                _perfectFreezeVisualRestRotation = _perfectFreezeVisual.Rotation;
            }

            _camera = GetNodeOrNull<Camera3D>(CameraPath);
            if (_camera == null)
            {
                _camera = GetTree().CurrentScene?.GetNodeOrNull<Camera3D>("Camera3D");
            }
            _snowballScene = GD.Load<PackedScene>("res://scenes/bullets/snowball.tscn");
            _missileScene = GD.Load<PackedScene>("res://scenes/bullets/snowMissile.tscn");

            if (_camera != null)
            {
                _cameraOffset = _camera.GlobalPosition - GlobalPosition;
                _cameraBaseRotation = _camera.Rotation;
            }

            CacheAnimationLengths();
            CreateHitboxes();
            EnsureRunMist();
            EnsureHoverWind();
            CreateJumpSfx();
            CreateFootstepSfx();
            CreateSwordRig();
            CreateCharacterRing();
            CreateMeleeRange();
            CreateHealthBar();
            CreateDizzyStars();

            var rangedId = GameState.Instance?.RangedWeapon ?? "snowball";
            if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--frostray") >= 0)
            {
                rangedId = "frostRay";   // 调试用：直接装备冰冻射线
            }

            if (IsControllable && rangedId == "frostRay")
            {
                _frostRay = new FrostRay { Name = "FrostRay" };
                AddChild(_frostRay);
            }
            if (IsControllable)
            {
                CreateReticle();
            }
            PlayClip("Idle");
            ApplyUltimateDebugArgs();
        }

        private void CacheAnimationLengths()
        {
            if (_anims == null)
            {
                return;
            }

            if (_anims.HasAnimation("RangedAttack") && _anims.GetAnimation("RangedAttack") is { } r && r.Length > 0.05f)
            {
                _rangedAnimLength = (float)r.Length;
            }

            if (_anims.HasAnimation("MeleeAttack") && _anims.GetAnimation("MeleeAttack") is { } m && m.Length > 0.05f)
            {
                _meleeAnimLength = (float)m.Length;
            }

            if (_anims.HasAnimation("Roll") && _anims.GetAnimation("Roll") is { } roll && roll.Length > 0.05f)
            {
                _rollAnimSpeed = (float)roll.Length / Mathf.Max(RollTime, 0.05f);
            }
        }

        public override void _PhysicsProcess(double delta)
        {
            var dt = (float)delta;
            // 上一帧使用非移动操作时，冰壶在本帧开头脱手；动作自身的即时推动/伤害已在上一帧跳过携带中的冰壶。
            FinalizeQueuedCurlingStoneRelease();
            TickTimers(dt);
            if (_perfectFreezeSpell == null && (IsControllable || _botActive) && !IsControlLocked)
            {
                PollMouse();
            }

            // 击飞过程中处于空中时，按空格可立即受身起身（无无敌）
            if (_stunPhase == 1 && !IsOnFloor() && TryConsumeAirRecoverInput())
            {
                BeginAirRecover();
                return;
            }

            if (_stunPhase > 0)
            {
                UpdateStunState(dt);
                return;
            }

            if (_perfectFreezeSpell != null)
            {
                // 完美冻结为完全定身施法：不移动、不转向、不受重力影响
                Velocity = Vector3.Zero;
            }
            else if (_rollTimer > 0f)
            {
                UpdateRoll(dt);
            }
            else
            {
                HandleMovement(dt);
                HandleVertical(dt);
            }

            if (_botActive && !IsControlLocked && _perfectFreezeSpell == null)
            {
                var aimDir = _botAimPoint - GlobalPosition;
                aimDir.Y = 0f;
                if (aimDir.LengthSquared() > 0.0001f)
                {
                    var targetYaw = Mathf.Atan2(aimDir.X, aimDir.Z);
                    Rotation = new Vector3(0f, Mathf.LerpAngle(Rotation.Y, targetYaw, Mathf.Clamp(dt * 8f, 0f, 1f)), 0f);
                }
            }

            UpdateUltimateSkill(dt);
            MoveAndSlide();
            UpdateFrostRayFiringAnim();
            UpdateMeleeRangeIndicator();
            UpdateMeleeChargeAnim();
            if (_perfectFreezeSpell != null)
            {
                StopLowerBodyAnimation();
            }
            UpdateSwordIdle(dt);
            UpdateHoverWind(dt);
            UpdateFootsteps(dt);
            if (_frostRay != null && _frostRay.IsLocked && _meleeCharging)
            {
                // 进入极光：取消近战蓄力，避免打断极光表现
                _meleeCharging = false;
                _meleeChargeTimer = 0f;
                if (_meleeRing != null)
                {
                    _meleeRing.Visible = false;
                    _meleeRing.Progress = 0f;
                }
            }

            if (_frostRay != null)
            {
                _frostRay.UpdateAim(GetAimPoint(), dt, GlobalPosition);
                _frostRay.UpdateBeam(GlobalPosition);

                // 冰冻射线蓄能/开火/极光期间收起近战武器
                if (_frostRay.State is FrostRay.RayState.Startup
                    or FrostRay.RayState.Firing
                    or FrostRay.RayState.UltimateAim
                    or FrostRay.RayState.Ultimate)
                {
                    SheatheSword(force: !_meleeCharging);
                }
            }

            if (IsControllable)
            {
                FollowCamera(dt);
                UpdateReticle();
            }
        }

        private void TickTimers(float dt)
        {
            var wasHitLocked = _hitLockTimer > 0f;
            _hitLockTimer = Mathf.Max(0f, _hitLockTimer - dt);
            if (wasHitLocked && _hitLockTimer <= 0f && _stunPhase == 0 && (_charging || _meleeCharging))
            {
                // 普通受击硬直结束后，继续之前的蓄力动画（蓄力进度本身未被中断）
                PlayChargeAnim();
            }

            _cooldown -= dt;
            _attackLock = Mathf.Max(0f, _attackLock - dt);

            // 蓄力进度累积与准星环刷新
            if (_meleeCharging)
            {
                _meleeChargeTimer += dt;

                if (_meleeRing != null)
                {
                    _meleeRing.Progress = Mathf.Clamp(_meleeChargeTimer / Mathf.Max(MeleeChargeTime, 0.05f), 0f, 1f);
                }
            }

            if (_charging)
            {
                _chargeTimer += dt;
                if (_rangedRing != null)
                {
                    _rangedRing.Progress = Mathf.Clamp(_chargeTimer / Mathf.Max(ChargeTime, 0.05f), 0f, 1f);
                }
            }
            _meleeTimer = Mathf.Max(0f, _meleeTimer - dt);
            TickUltimatePersistentEffects(dt);

            if (_rollRecovery > 0f)
            {
                _rollRecovery = Mathf.Max(0f, _rollRecovery - dt);
                var k = 1f - (_rollRecovery / Mathf.Max(RollRecoveryTime, 0.01f));
                _speedScale = Mathf.Lerp(RollRecoverySpeedScale, 1f, k * k);
            }
            else
            {
                _speedScale = 1f;
            }

            if (!_hovering && !IsFreezingMistChanneling)
            {
                Mana = Mathf.Min(MaxMana, Mana + 12f * dt);
            }

            Stamina = Mathf.Min(MaxStamina, Stamina + 18f * dt);
            HandleAbilities();
            TickUltimateSmoke(dt);
        }

        private void HandleMovement(float dt)
        {
            var input = Vector2.Zero;
            if ((IsControllable || _botActive) && !IsControlLocked)
            {
                if (_botActive)
                {
                    input = _botMoveInput;
                }
                else
                {
                    input = new Vector2(Input.GetAxis("moveLeft", "moveRight"), Input.GetAxis("moveUp", "moveDown"));
                    if (input.LengthSquared() < 0.01f)
                    {
                        input = new Vector2(
                            (Input.IsKeyPressed(Key.D) ? 1f : 0f) - (Input.IsKeyPressed(Key.A) ? 1f : 0f),
                            (Input.IsKeyPressed(Key.S) ? 1f : 0f) - (Input.IsKeyPressed(Key.W) ? 1f : 0f));
                    }
                }
            }

            var direction = new Vector3(input.X, 0f, input.Y);
            var attacking = _attackLock > 0f;
            var frostAiming = _frostRay != null
                && _frostRay.State is FrostRay.RayState.Startup or FrostRay.RayState.Firing;
            var speed = ((IsControllable && Input.IsActionPressed("sneak")) ? SneakSpeed : MoveSpeed) * _speedScale;

            if (_charging)
            {
                // 蓄力完成：彻底定身；蓄力中：大幅减速
                speed *= _chargeTimer >= ChargeTime ? 0f : ChargeMoveSpeedScale;
            }

            if (attacking)
            {
                speed *= AttackMoveSpeedScale;

                // 冲刺起手阶段额外压制自主移动，突出"顿一下再冲"的爆发感
                if (_lungeTimer > LungeTime * 0.5f)
                {
                    speed *= 0.35f;
                }
            }

            // 冰冻射线蓄能/开火：角色逐渐转向瞄准方向（不瞬转）
            if (frostAiming)
            {
                // 朝向浮游炮当前瞄准方向（它本身已是渐变值）
                var targetYaw = _frostRay.EmitterAimYaw;
                var diff = Mathf.Wrap(targetYaw - Rotation.Y, -Mathf.Pi, Mathf.Pi);
                var step = FrostAimFaceSpeed * dt;
                Rotation = new Vector3(0f, Rotation.Y + Mathf.Clamp(diff, -step, step), 0f);
            }

            // 冰冻射线：蓄能、持续开火、极光前摇都减速
            if (_frostRay != null)
            {
                if (_frostRay.IsLocked)
                {
                    speed = 0f;   // 极光锁定期间角色静止
                }
                else if (_frostRay.State is FrostRay.RayState.Startup
                    or FrostRay.RayState.Firing)
                {
                    speed *= 0.5f;   // 开火时移速减半
                }
            }

            if (IsLightHitStun)
            {
                speed *= LightHitMoveSpeedScale;   // 普通受击仍可移动，但会减速
            }

            if (direction.LengthSquared() > 0.01f)
            {
                direction = direction.Normalized();
                var desired = new Vector3(direction.X * speed, 0f, direction.Z * speed);
                var accel = new Vector3(Velocity.X, 0f, Velocity.Z).MoveToward(desired, MoveAcceleration * dt);
                Velocity = new Vector3(accel.X, Velocity.Y, accel.Z);



                if (!attacking && !frostAiming && !(_frostRay?.IsLocked ?? false))
                {
                    var targetYaw = Mathf.Atan2(direction.X, direction.Z);   // +Z 正面朝向移动方向
                    var yawDiff = Mathf.Wrap(targetYaw - Rotation.Y, -Mathf.Pi, Mathf.Pi);
                    Rotation = new Vector3(0f, Rotation.Y + yawDiff * Mathf.Clamp(dt * 12f, 0f, 1f), 0f);
                }

                if (IsOnFloor() && _attackLock <= 0f && !_charging && !_meleeCharging && !_frostFiringAnim && !IsLightHitStun)
                {
                    PlayClip((IsControllable && Input.IsActionPressed("sneak")) ? "Sneak" : "Run");
                }
            }
            else
            {
                var slowed = new Vector3(Velocity.X, 0f, Velocity.Z).MoveToward(Vector3.Zero, MoveFriction * dt);
                Velocity = new Vector3(slowed.X, Velocity.Y, slowed.Z);
                if (IsOnFloor() && _attackLock <= 0f && !_charging && !_meleeCharging && !_frostFiringAnim && !IsLightHitStun)
                {
                    PlayClip((IsControllable && Input.IsActionPressed("sneak")) ? "Sneak" : "Idle");
                }
            }


            // 潜行动画速度跟随实际移动速度；几乎静止时定格当前帧
            if ((IsControllable && Input.IsActionPressed("sneak")) && IsOnFloor() && _attackLock <= 0f && !IsLightHitStun && _anims != null)
            {
                var hspeed = new Vector2(Velocity.X, Velocity.Z).Length();
                _anims.SpeedScale = hspeed < 0.12f
                    ? 0f
                    : Mathf.Clamp(hspeed / Mathf.Max(SneakSpeed, 0.1f), 0.3f, 1.4f) * SneakAnimSpeed;
            }

            // 跑步脚底小粒子：潜行/蓄力/翻滚/静止时不发射
            if (_runMist != null && IsInstanceValid(_runMist))
            {
                var moving = direction.LengthSquared() > 0.01f;
                var running = IsOnFloor() && moving && !(IsControllable && Input.IsActionPressed("sneak")) && !_charging && _rollTimer <= 0f;
                _runMist.Emitting = running;
            }

            if ((IsControllable && !IsControlLocked && Input.IsActionJustPressed("roll")) && !(_frostRay?.IsLocked ?? false))
            {
                // 翻滚打断冰冻射线发射
                _frostRay?.CancelFire();
                StartRoll(direction);
            }

            ApplyLunge(dt);
        }

        private void UpdateRoll(float dt)
        {
            _rollTimer -= dt;
            var step = Mathf.Min(RollDistance / Mathf.Max(RollTime, 0.01f), _rollDistanceLeft / Mathf.Max(dt, 0.001f));
            _rollDistanceLeft -= step * dt;
            Velocity = new Vector3(_rollDirection.X * step, Velocity.Y, _rollDirection.Z * step);

            if (_rollDistanceLeft <= 0.001f)
            {
                _rollTimer = 0f;
                _rollRecovery = RollRecoveryTime;
                _speedScale = RollRecoverySpeedScale;

                if (_charging)
                {
                    PlayChargeAnim();   // 翻滚滚完继续蓄力
                }
                else if (_meleeCharging)
                {
                    PlayChargeAnim();   // 近战蓄力同理
                }

                StopRollMist();
            }

            HandleVertical(dt);
        }

        /// <summary>挥砍前冲：与输入无关，起手后立即生效（地面与空中都可用）。</summary>
        private void ApplyLunge(float dt)
        {
            if (_lungeTimer <= 0f)
            {
                return;
            }

            _lungeTimer -= dt;

            // 空中冲刺稍弱一些，保留垂直速度
            var strength = IsOnFloor() ? 1f : (_hovering ? 0.9f : 0.65f);   // 悬浮冲刺接近地面手感
            var heavyBoost = _heavyLunge ? 1.25f : 1f;
            var lunge = new Vector3(_lungeDir.X * LungeSpeed * strength * heavyBoost, 0f, _lungeDir.Z * LungeSpeed * strength * heavyBoost);
            Velocity = new Vector3(
                Mathf.Lerp(Velocity.X, lunge.X, 0.75f),
                Velocity.Y,
                Mathf.Lerp(Velocity.Z, lunge.Z, 0.75f));
        }

        private void StartRoll(Vector3 direction)
        {
            // 翻滚是主动脱离动作：可立即打断剑状制雪机，并清掉它留下的动作锁。
            if (_ultimateId == "swordSnowMachine")
            {
                InterruptUltimateSkill(true);
                _attackLock = 0f;
                LogUltimateSmoke("rollInterrupt swordSnowMachine");
            }

            if (direction.LengthSquared() < 0.01f)
            {
                direction = -GlobalTransform.Basis.Z;
            }

            _rollDirection = direction.Normalized();
            _hovering = false;
            _hoverBlocked = true;
            _rollTimer = RollTime;
            _rollDistanceLeft = RollDistance;
            PlayClip("Roll");
            StartRollMist();
        }

        /// <summary>起跳 / 二段跳音效（3D 定位，跟随角色）。</summary>
        private void CreateJumpSfx()
        {
            _jumpSfx = new AudioStreamPlayer3D
            {
                Name = "JumpSfx",
                Bus = "SFX",
                Stream = GD.Load<AudioStream>("res://gameAsset/audios/sfx/jump/jump_land.ogg"),
                UnitSize = 6f,
                MaxDistance = 30f,
                VolumeDb = 2f,
            };
            AddChild(_jumpSfx);

            _doubleJumpSfx = new AudioStreamPlayer3D
            {
                Name = "DoubleJumpSfx",
                Bus = "SFX",
                Stream = GD.Load<AudioStream>("res://gameAsset/audios/sfx/jump/jump_double.ogg"),
                UnitSize = 6f,
                MaxDistance = 30f,
                VolumeDb = 2f,
            };
            AddChild(_doubleJumpSfx);

            var hoverStream = GD.Load<AudioStream>("res://gameAsset/audios/sfx/jump/hover.ogg");   // 单次播放

            _hoverSfx = new AudioStreamPlayer3D
            {
                Name = "HoverSfx",
                Bus = "SFX",
                Stream = hoverStream,
                UnitSize = 6f,
                MaxDistance = 30f,
                VolumeDb = -20f,          // 从静音淡入
            };
            AddChild(_hoverSfx);

            _throwSfx = CreateWeaponSfx("ThrowSfx", "res://gameAsset/audios/sfx/weapon/snowball/snowball_throw.ogg");
            _throwSfx.VolumeDb = 7f;   // 雪球投掷整体提高音量
            _missileThrowSfx = CreateWeaponSfx("MissileThrowSfx", "res://gameAsset/audios/sfx/weapon/snowball/snowball_special_missileThrow.ogg");
            _missileBlastSfx = CreateWeaponSfx("MissileBlastSfx", "res://gameAsset/audios/sfx/weapon/snowball/snowball_special_missileBlast.ogg");

            _swordSlashSfx1 = CreateWeaponSfx("SwordSlashSfx1", "res://gameAsset/audios/sfx/weapon/snowSword/snowSword_slash_1.ogg");
            _swordSlashSfx2 = CreateWeaponSfx("SwordSlashSfx2", "res://gameAsset/audios/sfx/weapon/snowSword/snowSword_slash_2.ogg");
            _swordDashSfx1 = CreateWeaponSfx("SwordDashSfx1", "res://gameAsset/audios/sfx/weapon/snowSword/snowSword_dash_1.ogg");
            _swordDashSfx2 = CreateWeaponSfx("SwordDashSfx2", "res://gameAsset/audios/sfx/weapon/snowSword/snowSword_dash_2.ogg");
            _swordHitSfx = CreateWeaponSfx("SwordHitSfx", "res://gameAsset/audios/sfx/weapon/snowSword/snowSword_hit.ogg");
            _swordWaveSfx = CreateWeaponSfx("SwordWaveSfx", "res://gameAsset/audios/sfx/weapon/snowSword/snowSword_swordWave.ogg");
            _swordWaveSfx.VolumeDb = 9f;
        }

        /// <summary>脚步音效：加载 footStep 文件夹下的全部音效，随机挑一个播放。</summary>
        private void CreateFootstepSfx()
        {
            var sounds = new System.Collections.Generic.List<AudioStream>();
            for (var i = 1; i <= 6; i++)
            {
                var stream = GD.Load<AudioStream>($"res://gameAsset/audios/sfx/footStep/footStep_{i}.ogg");
                if (stream != null)
                {
                    sounds.Add(stream);
                }
            }

            _footstepSounds = sounds.ToArray();

            // 音源池：4 个轮流使用，新的脚步不会打断上一声
            for (var i = 0; i < 4; i++)
            {
                var player = new AudioStreamPlayer3D
                {
                    Name = $"FootstepSfx{i}",
                    Bus = "SFX",
                    UnitSize = 7f,
                    MaxDistance = 30f,
                    VolumeDb = 8f,
                };
                AddChild(player);
                _footstepPool.Add(player);
            }
        }

        /// <summary>悬浮且移动时喷风痕；转向越快，新发射的风痕越小（切换固定尺寸档位），已发射粒子保持原尺寸。</summary>
        private void UpdateHoverWind(float dt)
        {
            if (_hoverWindGroup.Count == 0)
            {
                return;
            }

            var speed = new Vector2(Velocity.X, Velocity.Z).Length();
            var active = _hovering && speed > 0.5f && _rollTimer <= 0f;

            // 角速度（rad/s）→ 归一化 0~1
            var yaw = Mathf.Atan2(Velocity.X, Velocity.Z);
            var delta = Mathf.Abs(Mathf.Wrap(yaw - _hoverLastYaw, -Mathf.Pi, Mathf.Pi));
            _hoverLastYaw = yaw;
            var angSpeed = dt > 0.0001f ? delta / dt : 0f;
            var turn = Mathf.Clamp(angSpeed / 2.5f, 0f, 1f);
            _hoverTurn = Mathf.Lerp(_hoverTurn, turn, Mathf.Clamp(dt * 10f, 0f, 1f));

            if (!active)
            {
                if (_hoverWindActive)
                {
                    _hoverWindActive = false;
                    foreach (var wind in _hoverWindGroup)
                    {
                        if (IsInstanceValid(wind))
                        {
                            wind.Emitting = false;   // 只停发射，旧粒子继续飘散
                        }
                    }

                    if (_hoverSpark != null && IsInstanceValid(_hoverSpark))
                    {
                        _hoverSpark.Emitting = false;
                    }
                }

                return;
            }

            _hoverWindActive = true;

            // 转向越快 → 新发射的粒子越小。已发射粒子的尺寸不会被改变，
            // 因此只切换“下一次发射使用哪一档固定尺寸的发射器”，不修改正在发射器上的 ScaleAmount。
            var tier = Mathf.RoundToInt(Mathf.Clamp(_hoverTurn, 0f, 1f) * (HoverWindTierScales.Length - 1));

            for (var i = 0; i < _hoverWindGroup.Count; i++)
            {
                var wind = _hoverWindGroup[i];
                if (!IsInstanceValid(wind))
                {
                    continue;
                }

                var tierIndex = i < _hoverWindTierIndices.Count ? _hoverWindTierIndices[i] : 0;
                wind.GlobalRotation = new Vector3(0f, yaw, 0f);
                wind.Emitting = tierIndex == tier;
            }

            if (_hoverSpark != null && IsInstanceValid(_hoverSpark))
            {
                _hoverSpark.GlobalRotation = new Vector3(0f, yaw, 0f);
                _hoverSpark.Emitting = true;
            }
        }

        /// <summary>脚步与移动动画的落脚帧同步：动画播放位置越过设定帧时发声。</summary>
        private void UpdateFootsteps(float dt)
        {
            if (_footstepSounds == null || _footstepSounds.Length == 0 || _footstepPool.Count == 0 || _anims == null)
            {
                return;
            }

            var sneaking = (IsControllable && Input.IsActionPressed("sneak"));
            var moving = new Vector2(Velocity.X, Velocity.Z).Length();
            var canStep = IsOnFloor() && !sneaking && !_charging && _rollTimer <= 0f && moving > 0.6f;

            var clip = _anims.CurrentAnimation;
            if (!canStep || clip != RunClipName || !_anims.HasAnimation(RunClipName))
            {
                _lastFootNorm = -1f;
                _lastFootClip = "";
                return;
            }

            var anim = _anims.GetAnimation(RunClipName);
            if (anim == null || anim.Length <= 0.01f)
            {
                return;
            }

            var norm = (float)(_anims.CurrentAnimationPosition / anim.Length);

            if (_lastFootClip != clip || norm < _lastFootNorm)
            {
                _lastFootNorm = norm;   // 动画重播或切换：重置，避免跳帧误触发
                _lastFootClip = clip;
                return;
            }

            foreach (var ratio in RunFootstepTimes)
            {
                if (ratio > _lastFootNorm && ratio <= norm)
                {
                    PlayFootstep();
                    break;
                }
            }

            _lastFootNorm = norm;
        }

        /// <summary>从池中取一个空闲音源播放随机脚步。</summary>
        private void PlayFootstep()
        {
            var player = _footstepPool[_footstepIndex % _footstepPool.Count];
            _footstepIndex++;

            player.Stream = _footstepSounds[(int)(GD.Randi() % (uint)_footstepSounds.Length)];
            player.PitchScale = (float)GD.RandRange(0.94, 1.06);
            player.Play();
        }

        /// <summary>悬浮音效：循环播放并淡入。</summary>
        private void StartHoverSfx()
        {
            if (_hoverSfx == null || _hoverSfx.Stream == null)
            {
                return;
            }

            if (!_hoverSfx.Playing)
            {
                _hoverSfx.StreamPaused = false;
                _hoverSfx.VolumeDb = -20f;
                _hoverSfx.PitchScale = (float)GD.RandRange(0.97, 1.03);
                _hoverSfx.Play();
            }

            _hoverSfxTween?.Kill();
            _hoverSfxTween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            _hoverSfxTween.TweenProperty(_hoverSfx, "volume_db", 6f, 0.22f);
        }

        /// <summary>结束悬浮：淡出后停止。</summary>
        private void StopHoverSfx()
        {
            if (_hoverSfx == null || !_hoverSfx.Playing)
            {
                return;
            }

            _hoverSfxTween?.Kill();
            _hoverSfxTween = CreateTween().SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);
            _hoverSfxTween.TweenProperty(_hoverSfx, "volume_db", -20f, 0.18f);
            _hoverSfxTween.TweenCallback(Callable.From(() =>
            {
                if (_hoverSfx != null && IsInstanceValid(_hoverSfx))
                {
                    _hoverSfx.Stop();
                }
            }));
        }

        /// <summary>创建武器音效（3D，跟随角色）。</summary>
        private AudioStreamPlayer3D CreateWeaponSfx(string name, string path)
        {
            var player = new AudioStreamPlayer3D
            {
                Name = name,
                Bus = "SFX",
                Stream = GD.Load<AudioStream>(path),
                UnitSize = 6f,
                MaxDistance = 32f,
                VolumeDb = 2f,
            };
            AddChild(player);
            return player;
        }

        private static void PlaySfx(AudioStreamPlayer3D player)
        {
            if (player == null || !IsInstanceValid(player) || player.Stream == null)
            {
                return;
            }

            player.PitchScale = (float)GD.RandRange(0.96, 1.04);   // 轻微音高变化，避免重复感
            player.Play();
        }

        /// <summary>风痕可用长度（短/中/长），混用让大小随机。</summary>
        private static readonly string[] HoverWindShapes =
        {
            "res://gameAsset/models/vfx/particles/mist/mistStreakS.gltf",
            "res://gameAsset/models/vfx/particles/mist/mistStreakM.gltf",
            "res://gameAsset/models/vfx/particles/mist/mistStreakL.gltf",
        };

        /// <summary>悬空风痕的固定尺寸档位：转向时只切换发射档位，不改变已发射粒子。</summary>
        private static readonly float[] HoverWindTierScales = { 1.0f, 0.82f, 0.64f, 0.48f, 0.32f };

        /// <summary>悬浮风痕发射器：三种长度 × 五个固定尺寸档位，每档独立开关。</summary>
        private void EnsureHoverWind()
        {
            if (_hoverWindGroup.Count > 0)
            {
                return;
            }

            for (var tier = 0; tier < HoverWindTierScales.Length; tier++)
            {
                var tierScale = HoverWindTierScales[tier];
                foreach (var path in HoverWindShapes)
                {
                    var wind = new CpuParticles3D
                    {
                        Name = "HoverWind",
                        Amount = 12,
                        Lifetime = 1.05f,
                        LocalCoords = false,
                        Direction = Vector3.Back,
                        Spread = 7f,
                        InitialVelocityMin = 0.35f,
                        InitialVelocityMax = 1.15f,
                        Gravity = new Vector3(0f, 0.12f, 0f),
                        DampingMin = 0.9f,
                        DampingMax = 1.8f,
                        ScaleAmountMin = 0.55f * tierScale,
                        ScaleAmountMax = 1.8f * tierScale,
                        Color = new Color(0.94f, 0.98f, 1f, 0.9f),
                        Mesh = LoadMistMesh(path, true),
                        EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
                        EmissionBoxExtents = new Vector3(0.32f, 0.42f, 0.16f),
                        Position = new Vector3(0f, 0.88f, -0.32f),
                        Emitting = false,
                    };

                    var ramp = new Gradient();
                    ramp.Colors = new[]
                    {
                        new Color(0.95f, 0.99f, 1f, 0.9f),
                        new Color(0.82f, 0.95f, 1f, 0.48f),
                        new Color(0.72f, 0.9f, 1f, 0f),
                    };
                    ramp.Offsets = new[] { 0f, 0.42f, 1f };
                    wind.ColorRamp = ramp;

                    AddChild(wind);
                    _hoverWindGroup.Add(wind);
                    _hoverWindTierIndices.Add(tier);
                }
            }

            // 细小雪花：夹在风痕之间跟随拖尾慢慢飘散，让悬空移动的轨迹更清楚
            _hoverSpark = new CpuParticles3D
            {
                Name = "HoverSpark",
                Amount = 14,
                Lifetime = 0.95f,
                LocalCoords = false,
                Direction = Vector3.Back,
                Spread = 16f,
                InitialVelocityMin = 0.25f,
                InitialVelocityMax = 1.0f,
                Gravity = new Vector3(0f, -0.12f, 0f),
                DampingMin = 0.5f,
                DampingMax = 1.3f,
                AngularVelocityMin = -120f,
                AngularVelocityMax = 120f,
                ScaleAmountMin = 0.32f,
                ScaleAmountMax = 0.78f,
                Color = new Color(0.86f, 0.97f, 1f, 0.95f),
                Mesh = CreateSnowflakeQuad(),
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
                EmissionBoxExtents = new Vector3(0.32f, 0.38f, 0.12f),
                Position = new Vector3(0f, 0.92f, -0.3f),
                Emitting = false,
            };
            var sparkRamp = new Gradient();
            sparkRamp.Colors = new[]
            {
                new Color(0.9f, 0.98f, 1f, 0.95f),
                new Color(0.72f, 0.92f, 1f, 0.55f),
                new Color(0.65f, 0.88f, 1f, 0f),
            };
            sparkRamp.Offsets = new[] { 0f, 0.5f, 1f };
            _hoverSpark.ColorRamp = sparkRamp;
            AddChild(_hoverSpark);
        }

        /// <summary>跑步脚底小粒子（常驻发射器，靠 Emitting 开关）。</summary>
        private void EnsureRunMist()
        {
            if (_runMist != null)
            {
                return;
            }

            var path = MistShapes[(int)(GD.Randi() % (uint)MistShapes.Length)];
            _runMist = new CpuParticles3D
            {
                Name = "RunMist",
                Amount = 14,
                Lifetime = 0.45f,
                LocalCoords = false,
                Direction = Vector3.Up,
                Spread = 55f,
                InitialVelocityMin = 0.25f,
                InitialVelocityMax = 1.2f,
                Gravity = new Vector3(0f, 0.6f, 0f),
                DampingMin = 1.2f,
                DampingMax = 2.4f,
                AngleMin = -180f,
                AngleMax = 180f,
                AngularVelocityMin = -90f,
                AngularVelocityMax = 90f,
                ScaleAmountMin = 0.12f,
                ScaleAmountMax = 0.3f,
                Color = new Color(0.96f, 0.99f, 1f, 0.7f),
                Mesh = LoadMistMesh(path),
                Position = new Vector3(0f, 0.05f, 0f),
                Emitting = false,
            };

            var shrink = new Curve();
            shrink.AddPoint(new Vector2(0f, 1f));
            shrink.AddPoint(new Vector2(0.5f, 0.6f));
            shrink.AddPoint(new Vector2(1f, 0.05f));
            _runMist.ScaleAmountCurve = shrink;

            var ramp = new Gradient();
            ramp.Colors = new[]
            {
                new Color(0.97f, 0.99f, 1f, 0.75f),
                new Color(0.95f, 0.98f, 1f, 0.35f),
                new Color(0.95f, 0.98f, 1f, 0f),
            };
            ramp.Offsets = new[] { 0f, 0.5f, 1f };
            _runMist.ColorRamp = ramp;

            AddChild(_runMist);
        }

        /// <summary>翻滚起手：脚底扬起雪雾。每次翻滚都新建一组粒子，上一组自然飘散完再回收。</summary>
        private void StartRollMist()
        {
            var group = new System.Collections.Generic.List<CpuParticles3D>();
            _rollMistGroup = group;

            // 每次翻滚都把所有形状都发射一遍，混合成自然的雪雾
            foreach (var path in MistShapes)
            {
                var mist = BuildMistEmitter(path);
                AddChild(mist);
                mist.Restart();
                group.Add(mist);
            }

            var cleanup = CreateTween();
            cleanup.TweenInterval(1.5f);
            cleanup.TweenCallback(Callable.From(() =>
            {
                foreach (var mist in group)
                {
                    if (IsInstanceValid(mist))
                    {
                        mist.QueueFree();
                    }
                }
            }));
        }

        /// <summary>按指定形状创建一个发射器，参数逐次随机。</summary>
        private CpuParticles3D BuildMistEmitter(string meshPath)
        {
            var sizeBias = (float)GD.RandRange(0.55, 1.4);

            var mist = new CpuParticles3D
            {
                Name = "RollMist",
                Amount = Mathf.RoundToInt((float)GD.RandRange(10f, 16f)),
                Lifetime = (float)GD.RandRange(0.75, 1.05),
                LocalCoords = false,
                Direction = Vector3.Up,
                Spread = (float)GD.RandRange(65f, 100f),
                InitialVelocityMin = (float)GD.RandRange(0.3f, 0.7f),
                InitialVelocityMax = (float)GD.RandRange(1.6f, 2.6f),
                Gravity = new Vector3(0f, (float)GD.RandRange(0.8f, 1.5f), 0f),
                DampingMin = (float)GD.RandRange(0.8f, 1.6f),
                DampingMax = (float)GD.RandRange(1.8f, 2.8f),
                AngleMin = -180f,
                AngleMax = 180f,
                AngularVelocityMin = (float)GD.RandRange(-150f, -60f),
                AngularVelocityMax = (float)GD.RandRange(60f, 150f),
                ScaleAmountMin = 0.22f * sizeBias,
                ScaleAmountMax = 0.7f * sizeBias,
                Color = new Color(0.95f, 0.98f, 1f, (float)GD.RandRange(0.7f, 0.9f)),
                Mesh = LoadMistMesh(meshPath),
                Position = new Vector3(0f, (float)GD.RandRange(0.04f, 0.1f), 0f),
                Emitting = true,
            };

            var shrink = new Curve();
            shrink.AddPoint(new Vector2(0f, 1.05f));
            shrink.AddPoint(new Vector2(0.4f, 0.8f));
            shrink.AddPoint(new Vector2(0.75f, 0.45f));
            shrink.AddPoint(new Vector2(1f, 0.08f));
            mist.ScaleAmountCurve = shrink;

            var ramp = new Gradient();
            ramp.Colors = new[]
            {
                new Color(0.96f, 0.99f, 1f, 0.85f),
                new Color(0.95f, 0.98f, 1f, 0.5f),
                new Color(0.95f, 0.98f, 1f, 0f),
            };
            ramp.Offsets = new[] { 0f, 0.55f, 1f };
            mist.ColorRamp = ramp;

            return mist;
        }

        /// <summary>翻滚雪雾可用的 3D 形状（随机挑选）。</summary>
        private static readonly string[] MistShapes =
        {
            "res://gameAsset/models/vfx/particles/mist/mistBlob.gltf",
            "res://gameAsset/models/vfx/particles/mist/mistPuff.gltf",
            "res://gameAsset/models/vfx/particles/mist/mistFlake.gltf",
            "res://gameAsset/models/vfx/particles/mist/mistTear.gltf",
        };

        /// <summary>取指定形状的雪雾网格，并套上雪雾材质。</summary>
        private static Mesh LoadMistMesh(string path, bool brightHover = false)
        {
            var scene = GD.Load<PackedScene>(path);
            if (scene != null)
            {
                var instance = scene.Instantiate<Node3D>();
                var found = instance.FindChild("*", true, false) as MeshInstance3D;
                var source = found?.Mesh;
                var result = source == null ? null : (Mesh)source.Duplicate();
                instance.QueueFree();

                if (result != null && result.GetSurfaceCount() > 0)
                {
                    result.SurfaceSetMaterial(0, CreateMistMaterial(brightHover));
                    return result;
                }
            }

            var fallback = new SphereMesh { Radius = 0.12f, Height = 0.24f, RadialSegments = 10, Rings = 6 };
            fallback.Material = (Material)CreateMistMaterial(brightHover);
            return fallback;
        }

        /// <summary>雪雾材质：柔软体积 + 边缘渐隐；悬空风痕使用更亮的冰蓝发光。</summary>
        private static ShaderMaterial CreateMistMaterial(bool brightHover = false)
        {
            var shader = GD.Load<Shader>("res://gameAsset/shaders/snowMistParticle.gdshader");
            var material = new ShaderMaterial { Shader = shader };
            var tint = (float)GD.RandRange(-0.03, 0.03);

            if (brightHover)
            {
                material.SetShaderParameter("core_color", new Color(0.93f + tint, 0.98f, 1f));
                material.SetShaderParameter("edge_color", new Color(0.55f, 0.84f, 1f));
                material.SetShaderParameter("softness", (float)GD.RandRange(1.25, 2.1));
                material.SetShaderParameter("alpha_mul", (float)GD.RandRange(0.9, 1.0));
                material.SetShaderParameter("glow", (float)GD.RandRange(0.45, 0.75));
            }
            else
            {
                material.SetShaderParameter("core_color", new Color(0.97f + tint, 0.99f, 1f));
                material.SetShaderParameter("edge_color", new Color(0.78f, 0.90f, 1f));
                material.SetShaderParameter("softness", (float)GD.RandRange(1.6, 3.0));
                material.SetShaderParameter("alpha_mul", (float)GD.RandRange(0.75, 0.95));
            }

            return material;
        }

        private void StopRollMist()
        {
            if (_rollMistGroup == null)
            {
                return;
            }

            foreach (var mist in _rollMistGroup)
            {
                if (IsInstanceValid(mist))
                {
                    mist.Emitting = false;   // 只停止发射，已存在的雪雾自然飘完
                }
            }

            _rollMistGroup = null;
        }

        private void HandleVertical(float dt)
        {
            // 翻滚期间禁止跳跃与悬浮，只保留重力
            if (_rollTimer > 0f)
            {
                _hovering = false;
                _hoverBlocked = true;
                Velocity += new Vector3(0f, -Gravity * dt, 0f);
                return;
            }

            var jumpPressed = false;
            var jumpHeld = false;
            var jumpHeldRaw = false;
            var jumpHeightScale = IsLightHitStun ? Mathf.Sqrt(LightHitJumpHeightScale) : 1f;

            if ((IsControllable || _botActive))
            {
                jumpHeldRaw = _botActive ? _botJumpHeld : Input.IsActionPressed("jump");

                if (!IsControlLocked)
                {
                    if (_botActive)
                    {
                        jumpPressed = _botJumpQueued;
                        _botJumpQueued = false;
                        jumpHeld = _botJumpHeld;
                    }
                    else
                    {
                        jumpPressed = Input.IsActionJustPressed("jump");
                        jumpHeld = jumpHeldRaw;
                    }
                }
            }

            if (jumpPressed && !_swinging && !_charging && !(_frostRay?.IsLocked ?? false))
            {
                if (IsOnFloor())
                {
                    _jumpsUsed = 1;
                    Velocity = new Vector3(Velocity.X, JumpVelocity * jumpHeightScale, Velocity.Z);
                    PlayClip("Jump");
                    PlaySfx(_jumpSfx);
                }
                else if (_jumpsUsed < 2)
                {
                    _jumpsUsed = 2;
                    Velocity = new Vector3(Velocity.X, JumpVelocity * 0.92f * jumpHeightScale, Velocity.Z);
                    PlayClip("Jump");
                    PlaySfx(_doubleJumpSfx);
                    PlayJumpBurst();
                }
            }

            // 用真实按住状态解除悬浮封锁：受击时即使仍按着空格，也不会在硬直结束后自动重新悬浮
            if (!jumpHeldRaw)
            {
                _hoverBlocked = false;
            }

            if (!IsOnFloor() && jumpHeld && !_hoverBlocked && Velocity.Y < 1.0f && Mana > 0f)
            {
                if (!_hovering)
                {
                    PlayClip("Float");
                    StartHoverSfx();
                }

                _hovering = true;
                Mana -= HoverManaPerSecond * dt;
                Velocity = new Vector3(Velocity.X, 0f, Velocity.Z);
                if (Mana <= 0f)
                {
                    Mana = 0f;
                    _hovering = false;
                    // 灵力耗尽而退出悬空：本次按住空格期间不再自动重新进入悬空
                    _hoverBlocked = true;
                    PlayClip("Jump");
                }
            }
            else
            {
                if (_hovering)
                {
                    PlayClip(IsOnFloor() ? "Idle" : "Jump");
                    StopHoverSfx();
                    if (Mana <= 0f)
                    {
                        _hoverBlocked = true;
                    }
                }

                _hovering = false;
                Velocity += new Vector3(0f, -Gravity * dt, 0f);
            }

            if (IsOnFloor())
            {
                _jumpsUsed = 0;
                _hoverBlocked = false;
                if (_hovering)
                {
                    _hovering = false;
                    PlayClip("Idle");
                }
            }
        }

        // ---------------------------------------------------------------- 攻击

        /// <summary>
        /// 受到伤害：普通命中播放 Hit 硬直；重击播放 Knockback 击飞，落地后 GetUp；生命归零进入 Dazed 晕倒。
        /// hitOrigin 用于决定击退/击飞方向；knockbackForce 为水平冲量（重击时还会叠加抬升速度）。
        /// </summary>
        public void TakeDamage(float amount, Vector3 hitOrigin, float knockbackForce = 0f, bool heavy = false, float stunTime = 2.6f)
        {
            if (IsDead || IsKnockdownInvulnerable)
            {
                return;
            }

            Health = Mathf.Max(0f, Health - amount);
            if (amount > 0f)
            {
                DamageNumberFx.Spawn(this, amount, GlobalPosition + Vector3.Up * 1.05f);
            }

            var knockedOut = Health <= 0f;
            var wasLaunching = _stunPhase == 1;
            if (knockedOut)
            {
                // 生命值归零：不再播放 Knockback 击倒，直接进入 Dazed 晕倒，本次眩晕结束时原地满血复活
                LosePowerOnKnockdown();
                _revivePending = true;
                _frostSuspensionActive = false;
                _frostSuspensionTimer = 0f;
                stunTime = Mathf.Max(stunTime, 2.6f);
            }

            // LvMax 冷冻冰雾在施法中拥有击飞霸体：扣血但不进入击飞/眩晕，使旋转不被打断。
            if (heavy && !knockedOut && _ultimateImmuneToInterrupt)
            {
                heavy = false;
            }

            // 被击飞/击倒：携带中的冰壶立刻脱手，不跟着受击位移一起移动。
            if (knockedOut || heavy)
            {
                ReleaseCarriedCurlingStoneForKnockback();
            }

            // 普通命中不打断攻击蓄力；只有击飞/致命眩晕才中断蓄力
            CancelHitInterruptedStates(knockedOut || heavy);
            if (knockedOut || heavy)
            {
                InterruptUltimateSkill(knockedOut);
            }

            var push = GlobalPosition - hitOrigin;
            push.Y = 0f;
            if (push.LengthSquared() < 0.0001f)
            {
                push = -GlobalTransform.Basis.Z;
            }

            push = push.Normalized();

            if (knockedOut)
            {
                _hitLockTimer = 0f;
                _stunPhase = 2;             // 直接进入晕倒，跳过 Knockback
                _stunPhaseTimer = 0f;
                _stunTimer = stunTime;
                _attackLock = Mathf.Max(_attackLock, _stunTimer + GetUpAnimTime + 0.1f);
                Velocity = new Vector3(0f, Mathf.Min(Velocity.Y, 0f), 0f);
                PlayClipForce("Dazed");
            }
            else if (heavy)
            {
                _hitLockTimer = 0f;
                var force = Mathf.Max(knockbackForce, 1.5f);
                var impulse = push * force + Vector3.Up * Mathf.Max(1.5f, force * 0.45f);

                // 已经处于击飞状态时再次受到击飞伤害：在现有速度上叠加冲量，而不是覆盖
                if (wasLaunching)
                {
                    Velocity += impulse;
                    _stunPhaseTimer = Mathf.Max(_stunPhaseTimer, KnockbackAnimTime);
                    _stunTimer = Mathf.Max(_stunTimer, stunTime);
                }
                else
                {
                    _stunPhase = 1;
                    _stunPhaseTimer = KnockbackAnimTime;
                    _stunTimer = stunTime;
                    Velocity = impulse;
                }

                // 连续重击只叠加击飞速度，不重新播放 Knockback 起手，避免击飞中闪回站立姿态。
                _attackLock = Mathf.Max(_attackLock, KnockbackAnimTime + GetUpAnimTime + 0.1f);
                if (!wasLaunching)
                {
                    PlayClipForce("Knockback");
                }

                // 击飞瞬间尚未消费的起跳请求不能当成下一帧的空中受身输入。
                _botJumpQueued = false;
            }
            else
            {
                _hitLockTimer = HitLockTime;
                if (knockbackForce > 0f)
                {
                    Velocity += push * knockbackForce;
                }

                // 空中击飞期间被追加轻击只结算伤害，不让 Hit 站立硬直覆盖 Knockback 倒地姿态。
                if (!wasLaunching)
                {
                    PlayClipForce("Hit");
                }
            }
        }

        /// <summary>
        /// 冰冻射线极光（蓄力攻击）命中后的浮空定身：将目标固定在当前水平位置上方一段时间，
        /// 期间不受重力下落，以便继续承受极光伤害和击飞效果。
        /// </summary>
        public void ApplyFrostSuspension(float duration, float liftHeight = 0.85f)
        {
            if (IsDead || IsKnockdownInvulnerable)
            {
                return;
            }

            // 被极光强制浮空同样属于非自主位移：冰壶脱手，不跟随浮空。
            ReleaseCarriedCurlingStoneForKnockback();

            if (!_frostSuspensionActive)
            {
                var groundY = GlobalPosition.Y;
                var from = GlobalPosition + Vector3.Up * 1.2f;
                var to = GlobalPosition + Vector3.Down * 6f;
                var query = PhysicsRayQueryParameters3D.Create(from, to);
                query.CollideWithAreas = false;
                query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
                var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
                if (hit.Count > 0)
                {
                    groundY = ((Vector3)hit["position"]).Y;
                }

                _frostSuspensionPoint = new Vector3(
                    GlobalPosition.X,
                    Mathf.Max(GlobalPosition.Y, groundY + liftHeight),
                    GlobalPosition.Z);
                _frostSuspensionActive = true;
                _hovering = false;
                _hoverBlocked = true;
                StopHoverSfx();
            }

            _frostSuspensionTimer = Mathf.Max(_frostSuspensionTimer, duration);
        }

        private bool TryConsumeAirRecoverInput()
        {
            if (IsDead)
            {
                return false;
            }

            if (IsControllable && Input.IsActionJustPressed("jump"))
            {
                return true;
            }

            if (_botActive && _botJumpQueued)
            {
                _botJumpQueued = false;
                return true;
            }

            return false;
        }

        /// <summary>空中受身：立刻取消击飞并极快过渡到 GetUp，但不赋予翻滚无敌。</summary>
        private void BeginAirRecover()
        {
            _stunPhase = 0;
            _stunPhaseTimer = 0f;
            _stunTimer = 0f;
            _hitLockTimer = 0f;
            _attackLock = 0f;
            _revivePending = false;
            _frostSuspensionActive = false;
            _frostSuspensionTimer = 0f;
            Velocity = new Vector3(0f, Mathf.Min(Velocity.Y, 0f), 0f);
            _hovering = false;
            _hoverBlocked = true;
            StopHoverSfx();
            PlayClipForce("GetUp", 0.02f);
        }

        private void CancelHitInterruptedStates(bool interruptAttacks = true)
        {
            if (interruptAttacks && _perfectFreezeSpell != null)
            {
                StopPerfectFreeze(false);
            }

            if (interruptAttacks)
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
                StopLowerBodyAnimation();
                if (_chargeSway != null)
                {
                    _chargeSway.Active = false;
                }
            }

            _rollTimer = 0f;
            _rollDistanceLeft = 0f;
            _rollRecovery = 0f;
            _speedScale = 1f;
            StopRollMist();

            // 受击立即取消漂浮/悬浮，并阻止本次长按空格中立即再次进入悬浮
            _hovering = false;
            _hoverBlocked = true;
            StopHoverSfx();
        }

        private void PlayClipForce(string clip, float blend = 0.06f)
        {
            if (_anims == null || !_anims.HasAnimation(clip))
            {
                return;
            }

            // 击飞姿态期间除了 Knockback/Dazed/GetUp，禁止任何后续动作动画覆盖倒地表现。
            if (_stunPhase == 1 && clip != "Knockback" && clip != "Dazed" && clip != "GetUp")
            {
                return;
            }

            _currentClip = clip;
            _anims.SpeedScale = 1f;
            _anims.Play(clip, blend);
        }

        /// <summary>击飞/眩晕阶段的物理与动画：击飞受重力与轻微水平阻尼，落地并在击飞计时结束后 GetUp；致命 Dazed 结束后恢复。</summary>
        private void UpdateStunState(float dt)
        {
            _stunTimer = Mathf.Max(0f, _stunTimer - dt);
            _stunPhaseTimer -= dt;

            if (_frostSuspensionActive && _stunPhase == 1)
            {
                _frostSuspensionTimer -= dt;
                if (_frostSuspensionTimer > 0f)
                {
                    // 定身浮空：朝固定悬停点收拢，忽略重力，保持在空中继续受击
                    var toHold = _frostSuspensionPoint - GlobalPosition;
                    Velocity = new Vector3(
                        Mathf.Clamp(toHold.X * 10f, -12f, 12f),
                        Mathf.Clamp(toHold.Y * 10f, -12f, 12f),
                        Mathf.Clamp(toHold.Z * 10f, -12f, 12f));
                    MoveAndSlide();
                    // 被击飞/定身期间也要驱动物理光束收回，避免极光粗光束残留
                    _frostRay?.UpdateBeam(GlobalPosition);
                    if (IsControllable)
                    {
                        FollowCamera(dt);
                        UpdateReticle();
                    }
                    return;
                }

                _frostSuspensionActive = false;
                _frostSuspensionTimer = 0f;
            }

            if (_stunPhase == 1)
            {
                Velocity += new Vector3(0f, -Gravity * dt, 0f);
                var flat = new Vector2(Velocity.X, Velocity.Z).MoveToward(Vector2.Zero, MoveFriction * 0.15f * dt);
                Velocity = new Vector3(flat.X, Velocity.Y, flat.Y);
            }
            else
            {
                Velocity = new Vector3(0f, Mathf.Min(Velocity.Y, 0f), 0f);
                Velocity += new Vector3(0f, -Gravity * dt, 0f);
            }

            MoveAndSlide();

            // 非致命重击：Knockback 结束后直接 GetUp，不播放 Dazed 眩晕动画
            if (_stunPhase == 1 && _stunPhaseTimer <= 0f && IsOnFloor())
            {
                _stunPhase = 3;
                _stunPhaseTimer = GetUpAnimTime;
                Velocity = new Vector3(0f, Mathf.Min(Velocity.Y, 0f), 0f);
                PlayClipForce("GetUp");
            }
            else if (_stunPhase == 2 && _stunTimer <= 0f)
            {
                // 只有生命值归零直接进入的 Dazed 才会走到这里：由 Dazed 平滑起身到 Idle
                _stunPhase = 3;
                _stunPhaseTimer = 0.35f;
                Velocity = new Vector3(0f, Mathf.Min(Velocity.Y, 0f), 0f);
                PlayClipForce("Idle", 0.35f);
            }
            else if (_stunPhase == 3 && _stunPhaseTimer <= 0f)
            {
                _stunPhase = 0;
                _attackLock = 0f;
                if (_revivePending)
                {
                    _revivePending = false;
                    Health = MaxHealth;
                    Mana = MaxMana;
                    Stamina = MaxStamina;
                }

                PlayClipForce("Idle");
            }

            // 被击倒/起身等受击硬直期间继续更新激光束，让被中断的极光按状态收束收回
            _frostRay?.UpdateBeam(GlobalPosition);

            if (IsControllable)
            {
                FollowCamera(dt);
                UpdateReticle();
            }
        }

        private void HandleAbilities()
        {
            if (_perfectFreezeSpell != null || !IsControllable || IsControlLocked || IsLightHitStun)
            {
                return;
            }

            if (Input.IsActionJustPressed("switchSpell")) SwitchSpell(1);
            if (Input.IsActionJustPressed("skill1")) TrySkill1();
            if (Input.IsActionJustPressed("skill2")) TrySkill2();
            if (Input.IsActionJustPressed("spell")) TrySpell();
            if (Input.IsActionJustPressed("item")) TryItem();
        }

        /// <summary>雪剑挥砍；chargeRatio ≥ 阈值时释放蓄力重击（范围 ×1.75 + 剑气）。</summary>
        public void TryMelee(float chargeRatio = 0f)
        {
            ScheduleCurlingStoneReleaseForAction();
            // 极光锁定期间不能近战
            if (_frostRay != null && _frostRay.IsLocked)
            {
                return;
            }

            if (_meleeTimer > 0f || Stamina < 8f) return;

            var ratio = Mathf.Clamp(chargeRatio, 0f, 1f);
            var full = ratio >= 0.999f;                    // 只有蓄满才发射剑气
            var heavy = ratio >= MeleeChargeThreshold;      // 蓄力过半即视为重击

            // 翻滚中：只有蓄力重击可以打断翻滚，普通近战不打断
            if (_rollTimer > 0f)
            {
                if (!heavy)
                {
                    return;
                }

                _rollTimer = 0f;
                _rollDistanceLeft = 0f;
                _rollRecovery = 0f;
                _speedScale = 1f;
                StopRollMist();
            }
            if (!BeginAction("melee", AttackLockTime)) return;

            _meleeTimer = 0.45f;
            Stamina -= heavy ? 14f : 8f;
            PlayAttackAnim("MeleeAttack", _meleeAnimLength);

            var rangeScale = Mathf.Lerp(1f, 1.45f, ratio);   // 攻击范围随蓄力连续增加
            var reach = MeleeRange * rangeScale;
            SwingBlade(rangeScale);

            // 判定延后到冲刺途中，让实际命中位置与预显示的扇形一致
            var hitReach = reach;
            var hitRatio = ratio;
            var lunge01 = Mathf.Clamp((rangeScale - 1f) / 0.45f, 0f, 1f);
            var hitDelay = 0.10f + LungeTime * Mathf.Lerp(1f, 1.4f, lunge01) * 0.75f;
            var timer = GetTree().CreateTimer(hitDelay);
            timer.Timeout += () =>
            {
                if (IsInstanceValid(this))
                {
                    DoMeleeHit(hitReach, hitRatio);
                }
            };

            OnMeleePerformed?.Invoke();

            if (full)
            {
                SpawnSwordWave();
            }
        }

        /// <summary>蓄力剑气：向前释放香蕉形弯月。</summary>
        private void SpawnSwordWave()
        {
            // 剑气音效略微延后，避免与挥剑声重叠而听不清
            GetTree().CreateTimer(0.10).Timeout += () =>
            {
                if (IsInstanceValid(this))
                {
                    PlaySfx(_swordWaveSfx);
                }
            };

            var scene = GD.Load<PackedScene>("res://scenes/bullets/snowSwordWave.tscn");
            if (scene == null)
            {
                return;
            }

            // 方向取当前瞄准点（鼠标），而不是角色朝向
            var aim = GetAimPoint();
            var dir = aim - GlobalPosition;
            dir.Y = 0f;
            if (dir.LengthSquared() < 0.0001f)
            {
                dir = GlobalTransform.Basis * Vector3.Back;
            }

            dir = dir.Normalized();

            var wave = scene.Instantiate<Node3D>();
            if (wave is SnowSwordWave swordWave)
            {
                swordWave.Shooter = this;
            }
            GetParent().AddChild(wave);
            wave.GlobalPosition = GlobalPosition + Vector3.Up * 1.05f + dir * 0.9f;
            // 剑气模型朝 +Z，转到瞄准方向
            wave.GlobalRotation = new Vector3(0f, Mathf.Atan2(dir.X, dir.Z), 0f);
        }

        public void TrySkill1()
        {
            TryUltimateSkill(0);
        }

        public void TrySkill2()
        {
            TryUltimateSkill(1);
        }

        public void TrySpell()
        {
            ScheduleCurlingStoneReleaseForAction();
            SheatheSword();
            // 符卡没有强制冷却；P 点足够且不在当前符卡施法流程中即可释放。
            if (_perfectFreezeSpell != null) return;

            var spellId = CurrentSpellId;
            if (string.IsNullOrEmpty(spellId))
            {
                return;
            }

            var cost = CurrentSpellPowerCost;
            if (Power + 0.0001f < cost)
            {
                OnSpellBlocked?.Invoke(cost);
                return;
            }

            if (spellId == "perfectFreeze" && _rollTimer > 0f) return;

            var lockTime = spellId == "perfectFreeze" ? PerfectFreezeSpell.TotalDuration : AttackLockTime;
            if (!BeginAction("spell", lockTime)) return;
            LastSpellCastPowerLevel = PowerLevel;
            if (!SpendPower(cost)) return;

            // 符卡优先级高于必杀技：可以打断正在释放的大/小必杀技。
            if (IsUltimateActive)
            {
                PreemptCurrentUltimate($"spell {spellId}");
            }

            _currentSpellCastId = spellId;
            SpellCastSerial++;
            LogUltimateSmoke($"spell {spellId} power={LastSpellCastPowerLevel}");
            NotifySpellCastBroadcast(this, spellId);

            if (spellId == "perfectFreeze")
            {
                StartPerfectFreeze();
                OnSpellCast?.Invoke();
                OnSpellCastPowered?.Invoke(LastSpellCastPowerLevel);
                return;
            }

            PlayAttackAnim("RangedAttack", _rangedAnimLength);
            OnSpellCast?.Invoke();
            OnSpellCastPowered?.Invoke(LastSpellCastPowerLevel);
        }

        /// <summary>进入完美冻结：清除普通攻击/蓄力状态，先播放蓄力前摇，再开始定身发射。</summary>
        private void StartPerfectFreeze()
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

            if (_chargeSway != null) { _chargeSway.Active = false; }
            _frostRay?.CancelFire();
            _hovering = false;
            _hoverBlocked = true;
            StopHoverSfx();
            Velocity = Vector3.Zero;

            EnsurePerfectFreezePose();
            if (_perfectFreezePose != null)
            {
                // 前摇阶段不举臂，由蓄力动作驱动手臂。
                _perfectFreezePose.Active = false;
            }

            StopLowerBodyAnimation();
            PlayChargeAnim();

            var spell = new PerfectFreezeSpell { Name = "PerfectFreezeSpell" };
            spell.WindupFinished += OnPerfectFreezeWindupFinished;
            spell.ShockwaveStarted += OnPerfectFreezeShockwaveStarted;
            spell.ShockwaveEnded += OnPerfectFreezeShockwaveEnded;
            spell.Released += OnPerfectFreezeReleased;
            spell.Finished += OnPerfectFreezeFinished;
            AddChild(spell);
            _perfectFreezeSpell = spell;
            spell.Begin(this, LastSpellCastPowerLevel);
        }

        private void EnsurePerfectFreezePose()
        {
            if (_perfectFreezePose != null || _anims == null || !IsInstanceValid(_anims))
            {
                return;
            }

            Skeleton3D skeleton = null;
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

            _perfectFreezePose = new PerfectFreezeArmPose
            {
                Name = "PerfectFreezePose",
                Skeleton = skeleton,
                Active = false,
            };

            // 放在 AnimationPlayer 下，确保在动画写入骨骼之后再覆盖手臂姿势。
            _anims.AddChild(_perfectFreezePose);
        }

        private void EnsurePerfectFreezeIkuPose()
        {
            if (_perfectFreezeIkuPose != null || _anims == null || !IsInstanceValid(_anims))
            {
                return;
            }

            Skeleton3D skeleton = null;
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

            _perfectFreezeIkuPose = new PerfectFreezeIkuPose
            {
                Name = "PerfectFreezeIkuPose",
                Skeleton = skeleton,
                Active = false,
            };

            // 放在手臂举高姿势之后，确保衣玖姿势最后覆盖手臂。
            _anims.AddChild(_perfectFreezeIkuPose);
        }

        private void StartPerfectFreezeSpin()
        {
            if (_perfectFreezeVisual == null || !IsInstanceValid(_perfectFreezeVisual))
            {
                return;
            }

            _perfectFreezeSpinTween?.Kill();
            _perfectFreezeVisual.Rotation = _perfectFreezeVisualRestRotation;
            _perfectFreezeSpinTween = CreateTween().SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Cubic);
            _perfectFreezeSpinTween.TweenProperty(
                _perfectFreezeVisual,
                "rotation:y",
                _perfectFreezeVisualRestRotation.Y + Mathf.Tau,
                PerfectFreezeSpell.ShockwaveDuration);
        }

        private void StopPerfectFreezeSpin(bool restore)
        {
            _perfectFreezeSpinTween?.Kill();
            _perfectFreezeSpinTween = null;
            if (restore && _perfectFreezeVisual != null && IsInstanceValid(_perfectFreezeVisual))
            {
                _perfectFreezeVisual.Rotation = _perfectFreezeVisualRestRotation;
            }
        }

        /// <summary>冲击波出现：角色原地转一整圈。</summary>
        private void OnPerfectFreezeShockwaveStarted(PerfectFreezeSpell spell)
        {
            if (!ReferenceEquals(_perfectFreezeSpell, spell))
            {
                return;
            }

            StartPerfectFreezeSpin();
        }

        /// <summary>冲击波结束：停下旋转，切换成永江衣玖招牌姿势，作为后摇并保持到恢复站立。</summary>
        private void OnPerfectFreezeShockwaveEnded(PerfectFreezeSpell spell)
        {
            if (!ReferenceEquals(_perfectFreezeSpell, spell))
            {
                return;
            }

            StopPerfectFreezeSpin(true);
            if (_perfectFreezePose != null)
            {
                _perfectFreezePose.Active = false;
            }

            EnsurePerfectFreezeIkuPose();
            if (_perfectFreezeIkuPose != null)
            {
                _perfectFreezeIkuPose.Active = true;
            }

            StopLowerBodyAnimation();
            PlayClipForce(IsOnFloor() ? "Idle" : "Float", 0.14f);
        }

        /// <summary>前摇结束：切到举臂施法姿势并开始发射。</summary>
        private void OnPerfectFreezeWindupFinished(PerfectFreezeSpell spell)
        {
            if (!ReferenceEquals(_perfectFreezeSpell, spell))
            {
                return;
            }

            if (_perfectFreezePose != null)
            {
                _perfectFreezePose.Active = true;
            }

            StopLowerBodyAnimation();
            PlayClipForce(IsOnFloor() ? "Idle" : "Float", 0.14f);
        }

        /// <summary>雪球释放：收起举臂姿势，进入后摇（仍由 PerfectFreezeSpell 定住）。</summary>
        private void OnPerfectFreezeReleased(PerfectFreezeSpell spell)
        {
            if (!ReferenceEquals(_perfectFreezeSpell, spell))
            {
                return;
            }

            if (_perfectFreezePose != null)
            {
                _perfectFreezePose.Active = false;
            }

            // 衣玖姿势保持，作为释放后的后摇，直到 PerfectFreezeFinished 才恢复站立。
            StopLowerBodyAnimation();
            PlayClipForce(IsOnFloor() ? "Idle" : "Float", 0.18f);
        }

        private void OnPerfectFreezeFinished(PerfectFreezeSpell spell)
        {
            if (!ReferenceEquals(_perfectFreezeSpell, spell))
            {
                return;
            }

            _perfectFreezeSpell = null;
            if (_lastActionId == "spell")
            {
                _attackLock = 0f;
            }
            StopPerfectFreezeSpin(true);
            if (_perfectFreezePose != null)
            {
                _perfectFreezePose.Active = false;
            }

            if (_perfectFreezeIkuPose != null)
            {
                _perfectFreezeIkuPose.Active = false;
            }

            StopLowerBodyAnimation();
            PlayClipForce(IsOnFloor() ? "Idle" : "Float", 0.2f);
        }

        /// <summary>打断完美冻结：清除定身、旋转与姿势；按需释放或清理剩余雪球。</summary>
        private void StopPerfectFreeze(bool clearProjectiles)
        {
            var spell = _perfectFreezeSpell;
            _perfectFreezeSpell = null;
            if (spell != null && IsInstanceValid(spell))
            {
                var continueEffect = !clearProjectiles && spell.HasShockwaveStarted;
                spell.WindupFinished -= OnPerfectFreezeWindupFinished;
                spell.ShockwaveStarted -= OnPerfectFreezeShockwaveStarted;
                spell.ShockwaveEnded -= OnPerfectFreezeShockwaveEnded;
                spell.Released -= OnPerfectFreezeReleased;
                spell.Finished -= OnPerfectFreezeFinished;

                if (continueEffect)
                {
                    // 冲击波已经生成：打断只结束施法者的动作，不终止符卡特效和已经产生的雪球。
                    spell.DetachFromCaster();
                }
                else
                {
                    spell.Cancel(clearProjectiles);
                }
            }

            StopPerfectFreezeSpin(true);
            if (_perfectFreezePose != null)
            {
                _perfectFreezePose.Active = false;
            }

            if (_perfectFreezeIkuPose != null)
            {
                _perfectFreezeIkuPose.Active = false;
            }

            StopLowerBodyAnimation();
        }

        public void TryItem()
        {
            ScheduleCurlingStoneReleaseForAction();
            SheatheSword();
            if (ItemCharges <= 0f) return;
            ItemCharges -= 1f;
            OnItemUsed?.Invoke();
        }

        private bool BeginAction(string actionId, float lockTime)
        {
            if (_attackLock > 0f)
            {
                if (!CanCancel(_lastActionId, actionId)) return false;
                _attackLock = 0f;
            }

            // 近战挥砍与远程射击都不打断悬浮（悬停中攻击是核心玩法）
            if (actionId != "melee" && actionId != "ranged" && actionId != "missile")
            {
                ExitHoverForAttack();
            }

            _lastActionId = actionId;
            _attackLock = lockTime;
            return true;
        }

        private static bool CanCancel(string from, string to)
        {
            if (from == to) return false;
            if (from == "melee" && to == "ranged") return false;
            return true;
        }

        private void ExitHoverForAttack()
        {
            if (!_hovering) return;
            _hovering = false;
            _hoverBlocked = true;
            PlayClip(IsOnFloor() ? "Idle" : "Jump");
        }

        private void PollMouse()
        {
            if ((!IsControllable && !_botActive) || IsControlLocked)
            {
                return;
            }

            var pressed = _botActive
                ? _botAttackHeld
                : !IsPointerOverBotPanel() && Input.IsMouseButtonPressed(MouseButton.Left);

            // 冰冻射线走独立分支（只接管左键，右键近战照常）
            if (_frostRay != null)
            {
                if (_rollTimer > 0f)
                {
                    // 翻滚期间禁止蓄力/发射：强制中断并吃掉输入
                    _frostRay.CancelFire();
                    _frostRay.SneakFiring = false;
                    UpdateFrostRayHud();
                }
                else
                {
                    if (pressed)
                    {
                        ScheduleCurlingStoneReleaseForAction();
                        _frostRay.SetEmitterVisible(true);
                        _frostRay.PressFire();
                    }
                    else
                    {
                        _frostRay.ReleaseFire();
                    }

                    _frostRay.SneakFiring = (IsControllable && Input.IsActionPressed("sneak"));
                    UpdateFrostRayHud();
                }
            }
            else
            {
                if (pressed && !_charging && _cooldown <= 0f)
                {
                    StartCharge();
                }
                else if (!pressed && _charging)
                {
                    ReleaseCharge();
                }
            }

            var meleePressed = (_botActive ? _botMeleeHeld : Input.IsMouseButtonPressed(MouseButton.Right))
                && !(_frostRay?.IsLocked ?? false);

            if (meleePressed && !_meleeCharging && _meleeTimer <= 0f)
            {
                ScheduleCurlingStoneReleaseForAction();
                _meleeCharging = true;
                _meleeChargeTimer = 0f;
                _previewOffsetSmooth = -1f;   // 下次显示时直接对齐

                // 切换近战：收起浮游炮（极光锁定期间不收起）
                if (_frostRay != null && !_frostRay.IsLocked)
                {
                    _frostRay.SetEmitterVisible(false);
                }

                // 蓄力姿态 + 提前亮剑（不打断悬浮）
                ShowSwordIdle();
                PlayChargeAnim();

                EnsureChargeSway();
                if (_chargeSway != null)
                {
                    _chargeSway.Active = true;
                }

                EnsureChargeRings();

                if (_meleeRing != null)
                {
                    _meleeRing.Visible = true;
                    _meleeRing.Progress = 0f;
                }
            }
            else if (!meleePressed && _meleeCharging)
            {
                var ratio = Mathf.Clamp(_meleeChargeTimer / Mathf.Max(MeleeChargeTime, 0.05f), 0f, 1f);
                _meleeCharging = false;
                _meleeChargeTimer = 0f;

                if (_chargeSway != null)
                {
                    _chargeSway.Active = false;
                }

                // 下半身从走路平滑过渡回站立，避免急停时腿部跳变
                if (_lowerAnims != null && _lowerAnims.IsPlaying())
                {
                    var idleLower = EnsureFilteredClip("Idle", "idleLower", keepLowerBody: true);
                    _lowerAnims.Play(idleLower, 0.18f);

                    var fade = CreateTween();
                    fade.TweenInterval(0.22f);
                    fade.TweenCallback(Callable.From(() =>
                    {
                        if (_lowerAnims != null)
                        {
                            _lowerAnims.Stop();
                        }
                    }));
                }

                if (_meleeRing != null)
                {
                    _meleeRing.Visible = false;
                    _meleeRing.Progress = 0f;
                }

                if (_anims != null && IsOnFloor() && _attackLock <= 0f)
                {
                    PlayClip((IsControllable && Input.IsActionPressed("sneak")) ? "Sneak" : "Idle");
                }

                TryMelee(ratio);
            }
        }

        private bool IsPointerOverBotPanel()
        {
            if (!IsInsideTree())
            {
                return false;
            }

            var hovered = GetViewport().GuiGetHoveredControl();
            while (hovered != null)
            {
                if (hovered.Name == "BotPanel" || hovered.Name == "BotRail")
                {
                    return true;
                }

                hovered = hovered.GetParent() as Control;
            }

            return false;
        }

        private void StartCharge()
        {
            ScheduleCurlingStoneReleaseForAction();
            SheatheSword();   // 开始远程蓄力也视为切武器
            _charging = true;
            _chargeTimer = 0f;

            PlayChargeAnim();

            EnsureChargeRings();

            if (_rangedRing != null)
            {
                _rangedRing.Visible = true;
                _rangedRing.Progress = 0f;
            }
        }

        /// <summary>近战大环 + 远程小环，都跟随准星。</summary>
        /// <summary>冰冻射线蓄力条：蓄力显示、极光后闪烁衰减。</summary>
        private void UpdateFrostRayHud()
        {
            if (_frostRay == null)
            {
                return;
            }

            EnsureChargeRings();
            if (_rangedRing == null)
            {
                return;
            }

            _rangedRing.Visible = _frostRay.Charge > 0.001f || _frostRay.State != FrostRay.RayState.Idle;
            _rangedRing.Progress = Mathf.Clamp(_frostRay.Charge, 0f, 1f);

            if (_frostRay.IsDraining)
            {
                // 过载衰减：环保持显示，只让内部进度颜色闪烁并变红
                _rangedRing.RingColor = new Color(1f, 0.18f, 0.22f);
                _rangedRing.FlashProgress = true;
            }
            else
            {
                _rangedRing.RingColor = new Color(0.92f, 0.98f, 1f);
                _rangedRing.FlashProgress = false;
            }
        }

        private void EnsureChargeRings()
        {
            if (_reticle == null)
            {
                return;
            }

            var parent = _reticle.GetParent();

            if (_rangedRing == null)
            {
                _rangedRing = new ChargeRing
                {
                    Radius = 28f,
                    RingColor = new Color(0.92f, 0.98f, 1f),   // 远程：偏白
                    FullColor = new Color(1f, 0.95f, 0.7f),
                };
                parent.AddChild(_rangedRing);
            }

            if (_meleeRing == null)
            {
                _meleeRing = new ChargeRing
                {
                    Radius = 46f,                               // 近战：缩小一些
                    RingColor = new Color(0.42f, 0.80f, 1f),    // 近战：冰蓝
                    FullColor = new Color(1f, 0.78f, 0.32f),
                };
                parent.AddChild(_meleeRing);
            }
        }

        /// <summary>播放蓄力循环动画（翻滚/受击后恢复用）。</summary>
        private void StopLowerBodyAnimation()
        {
            if (_lowerAnims != null && _lowerAnims.IsPlaying())
            {
                _lowerAnims.Stop();
            }
        }

        private void PlayChargeAnim()
        {
            if (_anims == null || !_anims.HasAnimation("Charge"))
            {
                PlayClip("RangedAttack");
                return;
            }

            var charge = _anims.GetAnimation("Charge");
            if (charge != null)
            {
                charge.LoopMode = Animation.LoopModeEnum.Linear;
            }

            _currentClip = "Charge";
            _anims.SpeedScale = 1f;
            // 蓄力动画要立刻到位：缩短混合时间并从头播放，避免 0.55s 的蓄力窗口被过渡吃掉
            _anims.Play("Charge", 0.08f);
            _anims.Seek(0.0, true);
        }

        private void ReleaseCharge()
        {
            _charging = false;
            var ratio = Mathf.Clamp(_chargeTimer / Mathf.Max(ChargeTime, 0.05f), 0f, 1f);
            var full = _chargeTimer >= ChargeTime;
            _chargeTimer = 0f;

            if (_rangedRing != null)
            {
                _rangedRing.Visible = false;
                _rangedRing.Progress = 0f;
            }

            if (_anims != null)
            {
                _anims.SpeedScale = 1f;
            }

            if (full)
            {
                LaunchMissile();
            }
            else
            {
                Shoot(ratio);   // 未蓄满：按蓄力量放大与增伤
            }
        }

        /// <summary>蓄力完成：发射雪导弹（直线加速 + 尾迹 + 爆炸范围伤害）。</summary>
        private void LaunchMissile()
        {
            if (_missileScene == null || Mana < MissileManaCost)
            {
                Shoot();
                return;
            }

            if (!BeginAction("missile", AttackLockTime))
            {
                return;
            }

            Mana -= MissileManaCost;
            _cooldown = 0.45f;

            var target = AimHitboxPoint() ?? GetAimPoint();
            var origin = GlobalPosition + new Vector3(0f, 1.05f, 0f);
            var dir = (target - origin).Normalized();
            FaceTarget(dir);

            PlaySfx(_missileThrowSfx);
            PlaySfx(_missileBlastSfx);   // 尾焰音效只播一次，不循环

            var missile = _missileScene.Instantiate<Node3D>();
            GetParent().AddChild(missile);
            missile.GlobalPosition = origin + dir * 0.8f;

            if (missile is SnowMissile shot)
            {
                shot.Direction = dir;
                shot.Shooter = this;
            }

            // 完整朝向：让弹体 -Z 轴对准飞行方向（含俯仰），再绕该轴滚转
            if (dir.LengthSquared() > 0.0001f && Mathf.Abs(dir.Dot(Vector3.Up)) < 0.99f)
            {
                missile.LookAt(missile.GlobalPosition - dir, Vector3.Up);   // 模型前方为 +Z
            }
            else
            {
                missile.Rotation = new Vector3(0f, Mathf.Atan2(dir.X, dir.Z), 0f);
            }

            PlayAttackAnim("RangedAttack", _rangedAnimLength);
        }

        private void Shoot(float chargeRatio = 0f)
        {
            ScheduleCurlingStoneReleaseForAction();
            SheatheSword();
            if (_snowballScene == null) return;

            var weaponId = !string.IsNullOrEmpty(_botRangedWeapon)
                ? _botRangedWeapon
                : GameState.Instance?.RangedWeapon ?? "snowball";
            var manaCost = weaponId switch { "snowMissile" => 12f, "snowOfuda" => 18f, _ => 6f };
            if (Mana < manaCost) return;
            if (!BeginAction("ranged", AttackLockTime)) return;

            Mana -= manaCost;
            _cooldown = ShootCooldown;

            var ball = _snowballScene.Instantiate<Node3D>();
            GetParent().AddChild(ball);

            var origin = GlobalPosition + new Vector3(0f, 1.0f, 0f);
            var target = GetAimPoint();


            // 光标压在受击盒上时，直接瞄该部位中心（支持爆头）
            var hitboxPoint = AimHitboxPoint();
            if (hitboxPoint.HasValue)
            {
                target = hitboxPoint.Value;
            }

            var dir = (target - origin).Normalized();
            FaceTarget(dir);                      // 射击瞬间快速转向目标
            ball.GlobalPosition = origin + dir * 0.7f;

            if (ball is Snowball shot)
            {
                var grow = Mathf.Lerp(1f, 2.2f, chargeRatio);          // 越蓄越大，更好命中
                shot.Scale = Vector3.One * grow;

                shot.Shooter = this;
                var baseDamage = weaponId switch
                {
                    "snowMissile" => 16f,
                    "snowOfuda" => 22f,
                    _ => 10f,
                };
                shot.Damage = Mathf.Min(baseDamage * (1f + 1.6f * chargeRatio), 36f);   // 不超过导弹 40

                // 平抛：初速只有水平分量，竖直方向交给重力
                shot.Velocity = dir * shot.Speed;    // 沿瞄准方向直线飞出（含高度差）
            }

            PlayAttackAnim("RangedAttack", _rangedAnimLength);
        }

        /// <summary>近战判定：145° 扇形多点采样，同一目标只结算一次。</summary>
        private void DoMeleeHit(float reach = 0f, float damageRatio = 0f)
        {
            var aim = GetAimPoint();
            var dir = aim - GlobalPosition;
            dir.Y = 0f;
            if (dir.LengthSquared() < 0.01f)
            {
                dir = -GlobalTransform.Basis.Z;
            }

            dir = dir.Normalized();
            var baseYaw = Mathf.Atan2(dir.X, dir.Z);
            var range = reach > 0f ? reach : MeleeRange;
            var fullCharge = damageRatio >= 0.999f;
            PushCurlingStonesFromMelee(dir, range, fullCharge);


            const float HalfArc = 72.5f;
            const int Samples = 9;
            var from = GlobalPosition + new Vector3(0f, 1.0f, 0f);
            var damaged = new System.Collections.Generic.HashSet<TrainingDummy>();
            var damagedPlayers = new System.Collections.Generic.HashSet<PlayerController>();
            var hitAny = false;

            for (var i = 0; i < Samples; i++)
            {
                var t = i / (float)(Samples - 1);
                var yaw = baseYaw + Mathf.DegToRad(Mathf.Lerp(-HalfArc, HalfArc, t));
                var sampleDir = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
                var to = from + sampleDir * range;

                var query = PhysicsRayQueryParameters3D.Create(from, to);
                query.CollideWithAreas = true;
                var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);

                Hitbox box = null;
                var headshot = false;
                var impactPoint = to;

                if (hit.Count > 0 && hit["collider"].As<GodotObject>() is Hitbox rayBox)
                {
                    box = rayBox;
                    impactPoint = (Vector3)hit["position"];
                }
                else
                {
                    // 射线没命中时用球形检测兜底，避免敌人略高于/低于射线而漏判
                    var sphere = new SphereShape3D { Radius = 0.85f };
                    var shapeQuery = new PhysicsShapeQueryParameters3D
                    {
                        Shape = sphere,
                        Transform = new Transform3D(Basis.Identity, from + sampleDir * (range * 0.85f)),
                        CollideWithAreas = true,
                    };

                    var overlaps = GetWorld3D().DirectSpaceState.IntersectShape(shapeQuery, 8);
                    foreach (var overlap in overlaps)
                    {
                        if (overlap["collider"].As<GodotObject>() is Hitbox shapeBox)
                        {
                            box = shapeBox;
                            impactPoint = from + sampleDir * (range * 0.85f);
                            break;
                        }
                    }
                }

                if (box == null)
                {
                    continue;
                }

                // 翻滚 / 倒地起身无敌中的目标不会吃近战伤害，也不会出现命中反馈
                if (box.Owner3D is PlayerController invulnerableTarget && invulnerableTarget.IsInvulnerable)
                {
                    continue;
                }

                headshot = box.PartName == "head";
                if (box.Owner3D is TrainingDummy dummy && damaged.Add(dummy))
                {
                    var damage = MeleeDamage * box.DamageMultiplier * (1f + 0.6f * damageRatio);
                    dummy.TakeDamage(damage);
                    AddPowerFromDamage(damage);
                }
                else if (box.Owner3D is PlayerController pc && pc != this && !pc.IsDead && !pc.IsInvulnerable && damagedPlayers.Add(pc))
                {
                    var damage = MeleeDamage * box.DamageMultiplier * (1f + 0.6f * damageRatio);
                    if (fullCharge)
                    {
                        // 满蓄力重击：直接进入 Knockback 击飞（附带抬升速度）
                        pc.TakeDamage(damage, GlobalPosition, 10f, true, 2.6f);
                    }
                    else
                    {
                        pc.TakeDamage(damage, GlobalPosition, 3f + 3f * damageRatio);
                    }
                    AddPowerFromDamage(damage);
                }

                if (!hitAny)
                {
                    hitAny = true;
                    SpawnMeleeImpact(impactPoint, headshot);

                    // 命中音效（每次挥砍只播一次）
                    PlaySfx(_swordHitSfx);
                }
            }
        }

        private void SpawnMeleeImpact(Vector3 position, bool headshot)
        {
            var scene = GD.Load<PackedScene>("res://scenes/vfx/snowEffect/snowImpactStar.tscn");
            if (scene == null)
            {
                return;
            }

            var fx = scene.Instantiate<Node3D>();
            GetParent().AddChild(fx);
            fx.GlobalPosition = position;

            if (!headshot)
            {
                return;
            }

            foreach (var node in fx.FindChildren("*", "GeometryInstance3D", true, false))
            {
                if (node is GeometryInstance3D g && g.MaterialOverride is BaseMaterial3D m)
                {
                    var copy = (BaseMaterial3D)m.Duplicate();
                    copy.AlbedoColor = new Color(1f, 0.85f, 0.45f);
                    copy.EmissionEnabled = true;
                    copy.Emission = new Color(1f, 0.8f, 0.4f);
                    copy.EmissionEnergyMultiplier = 2.5f;
                    g.MaterialOverride = copy;
                }
            }
        }

        /// <summary>快速转向：用 0.12s 的渐变把朝向对准目标方向。</summary>
        private void FaceTarget(Vector3 direction)
        {
            var flat = new Vector3(direction.X, 0f, direction.Z);
            if (flat.LengthSquared() < 0.0001f)
            {
                return;
            }

            var yaw = Mathf.Atan2(flat.X, flat.Z);   // +Z 正面朝向目标
            var tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            tween.TweenProperty(this, "rotation:y", yaw, 0.12f);
        }

        /// <summary>鼠标当前指向的可攻击敌人受击盒；用于冷冻光束的狙击锁定。</summary>
        private Hitbox? FindMouseHoverEnemyHitbox(out Vector3 point)
        {
            point = default;
            if (_camera == null)
            {
                return null;
            }

            var mouse = GetViewport().GetMousePosition();
            var from = _camera.ProjectRayOrigin(mouse);
            var to = from + _camera.ProjectRayNormal(mouse) * 100f;
            var query = PhysicsRayQueryParameters3D.Create(from, to);
            query.CollideWithBodies = false;
            query.CollideWithAreas = true;
            var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
            if (hit.Count == 0 || hit["collider"].As<GodotObject>() is not Hitbox box
                || !IsFreezingBeamTarget(box.Owner3D))
            {
                return null;
            }

            point = HitboxCenter(box);
            return box;
        }

        private bool IsFreezingBeamTarget(Node3D? owner)
        {
            if (owner is PlayerController player)
            {
                return player != this && !player.IsDead && IsHostileTo(player);
            }

            if (owner is TrainingDummy dummy)
            {
                return !dummy.IsDead;
            }

            return false;
        }

        /// <summary>光标射线命中受击盒或可锁定冰壶时，返回目标的世界中心。</summary>
        private Vector3? AimHitboxPoint()
        {
            if (_botActive)
            {
                return _botAimPoint;
            }

            return FindMouseHoverTarget()?.Point;
        }

        /// <summary>
        /// 鼠标悬停目标：受击盒(1/2)或可锁定冰壶(3)。
        /// 同一鼠标射线上两者同时存在时按射线命中距离取更近者，避免冰壶被身后的敌人抢走。
        /// </summary>
        private (Vector3 Point, int State)? FindMouseHoverTarget()
        {
            if (_camera == null)
            {
                return null;
            }

            var mouse = GetViewport().GetMousePosition();
            var from = _camera.ProjectRayOrigin(mouse);
            var to = from + _camera.ProjectRayNormal(mouse) * 100f;

            (Vector3 Point, int State)? best = null;
            var bestDistance = float.MaxValue;

            var hitboxQuery = PhysicsRayQueryParameters3D.Create(from, to);
            hitboxQuery.CollideWithBodies = false;   // 只检测受击盒（Area3D），忽略角色胶囊
            hitboxQuery.CollideWithAreas = true;
            var hit = GetWorld3D().DirectSpaceState.IntersectRay(hitboxQuery);
            if (hit.Count > 0 && hit["collider"].As<GodotObject>() is Hitbox box)
            {
                best = (HitboxCenter(box), box.PartName == "head" ? 2 : 1);
                bestDistance = from.DistanceTo((Vector3)hit["position"]);
            }

            // 鼠标悬停在召唤出的冰壶上时，同样按跨高度狙击处理。
            var stoneQuery = PhysicsRayQueryParameters3D.Create(from, to);
            stoneQuery.CollideWithBodies = true;
            stoneQuery.CollideWithAreas = false;
            stoneQuery.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
            var stoneHit = GetWorld3D().DirectSpaceState.IntersectRay(stoneQuery);
            if (stoneHit.Count > 0
                && stoneHit["collider"].As<GodotObject>() is UltimateIceCurlStone stone
                && stone.IsLockTargetable)
            {
                var stoneDistance = from.DistanceTo((Vector3)stoneHit["position"]);
                if (stoneDistance < bestDistance)
                {
                    best = (stone.GlobalPosition, 3);
                }
            }

            return best;
        }

        /// <summary>受击盒的真实几何中心：Hitbox 节点只是容器，形状在其 CollisionShape3D 子节点上。</summary>
        private static Vector3 HitboxCenter(Hitbox box)
        {
            foreach (var child in box.GetChildren())
            {
                if (child is CollisionShape3D shape)
                {
                    return shape.GlobalPosition;
                }
            }

            return box.GlobalPosition;
        }

        private Vector3 GetAimPoint()
        {
            if (_botActive)
            {
                return _botAimPoint;
            }

            if (_camera == null) return GlobalPosition;

            var mouse = GetViewport().GetMousePosition();
            var origin = _camera.ProjectRayOrigin(mouse);
            var normal = _camera.ProjectRayNormal(mouse);
            if (Mathf.Abs(normal.Y) < 0.0001f) return GlobalPosition;
            return origin + normal * (-origin.Y / normal.Y);
        }

        // ---------------------------------------------------------------- 相机

        private void FollowCamera(float dt)
        {
            if (_camera == null) return;

            var viewport = GetViewport().GetVisibleRect().Size;
            var mouse = GetViewport().GetMousePosition();
            var norm = new Vector2(
                (mouse.X - viewport.X * 0.5f) / Mathf.Max(viewport.X * 0.5f, 1f),
                (mouse.Y - viewport.Y * 0.5f) / Mathf.Max(viewport.Y * 0.5f, 1f)).Clamp(-Vector2.One, Vector2.One);

            var desired = new Vector3(norm.X, 0f, norm.Y) * AimOffsetMax;
            _aimOffset = _aimOffset.Lerp(desired, Mathf.Clamp(dt * AimOffsetSmooth, 0f, 1f));

            var target = GlobalPosition + _cameraOffset + _aimOffset;
            _camera.GlobalPosition = _camera.GlobalPosition.Lerp(target, Mathf.Clamp(dt * 6f, 0f, 1f));

            var yaw = -norm.X * AimYawMax;
            var pitch = -norm.Y * AimPitchMax;
            _aimRotOffset = _aimRotOffset.Lerp(new Vector2(yaw, pitch), Mathf.Clamp(dt * AimOffsetSmooth, 0f, 1f));
            _camera.Rotation = _cameraBaseRotation + new Vector3(Mathf.DegToRad(_aimRotOffset.Y), Mathf.DegToRad(_aimRotOffset.X), 0f);
        }

        // ---------------------------------------------------------------- 视觉

        /// <summary>分体受击盒：头部（2 倍伤害）+ 躯干（1 倍），挂在自身节点上。</summary>
        private void CreateHitboxes()
        {
            AddHitbox("head", 1.5f, new SphereShape3D { Radius = 0.22f }, new Vector3(0f, 1.45f, 0f));
            AddHitbox("body", 1f, new CapsuleShape3D { Radius = 0.3f, Height = 0.9f }, new Vector3(0f, 0.85f, 0f));
        }

        private void AddHitbox(string part, float multiplier, Shape3D shape, Vector3 offset)
        {
            var area = new Hitbox
            {
                Name = part == "head" ? "HeadHitbox" : "BodyHitbox",
                PartName = part,
                DamageMultiplier = multiplier,
                Owner3D = this,
            };
            var collision = new CollisionShape3D
            {
                Name = part == "head" ? "HeadShape" : "BodyShape",
                Shape = shape,
                Position = offset,
            };
            area.AddChild(collision);
            AddChild(area);
        }



        /// <summary>近战攻击范围指示器（蓄力时显示）。</summary>
        private void CreateMeleeRange()
        {
            _meleeRange = new MeleeRangeIndicator { Name = "MeleeRange" };
            AddChild(_meleeRange);
            RefreshAttackPreview();
        }

        private static readonly Color SelfAttackPreviewFill = new(0.16f, 0.88f, 0.30f, 1f);
        private static readonly Color SelfAttackPreviewEdge = new(0.62f, 1f, 0.68f, 1f);
        private static readonly Color AllyAttackPreviewFill = new(0.45f, 0.80f, 1f, 1f);
        private static readonly Color AllyAttackPreviewEdge = new(0.95f, 1f, 1f, 1f);
        private static readonly Color EnemyAttackPreviewFill = new(0.95f, 0.10f, 0.12f, 1f);
        private static readonly Color EnemyAttackPreviewEdge = new(1f, 0.45f, 0.45f, 1f);

        /// <summary>是否为敌方预显示：训练人偶视为敌人；其它角色按阵营与本地玩家比较。</summary>
        private bool IsEnemyAttackPreview()
        {
            if (IsTrainingDummy)
            {
                return true;
            }

            if (IsControllable)
            {
                return false;
            }

            return GameState.Instance == null || TeamSide != GameState.Instance.TeamSide;
        }

        /// <summary>刷新攻击预显示：自己绿色、队友蓝色、敌人红色（联网修改 TeamSide 后可再次调用）。</summary>
        public void RefreshAttackPreview()
        {
            if (_meleeRange == null || !IsInstanceValid(_meleeRange))
            {
                return;
            }

            if (IsControllable)
            {
                _meleeRange.SetPreviewColors(SelfAttackPreviewFill, SelfAttackPreviewEdge);
            }
            else if (IsEnemyAttackPreview())
            {
                _meleeRange.SetPreviewColors(EnemyAttackPreviewFill, EnemyAttackPreviewEdge);
            }
            else
            {
                _meleeRange.SetPreviewColors(AllyAttackPreviewFill, AllyAttackPreviewEdge);
            }
        }

        /// <summary>脚下显示圈：循环旋转呼吸，之后可用来显示攻击范围。</summary>
        private void CreateCharacterRing()
        {
            var scene = GD.Load<PackedScene>("res://scenes/vfx/character/characterRing.tscn");
            if (scene == null)
            {
                return;
            }

            var ring = scene.Instantiate<CharacterRing>();
            ring.Name = "CharacterRing";
            ring.Tint = ResolveRingColor();
            _characterRing = ring;
            AddChild(ring);
        }

        private static readonly Color SelfRingColor = new(0.36f, 0.95f, 0.45f, 1f);
        private static readonly Color AllyRingColor = new(0.55f, 0.86f, 1f, 1f);
        private static readonly Color EnemyRingColor = new(1f, 0.32f, 0.28f, 1f);

        /// <summary>脚下圈配色：自己绿色、敌人红色、队友保持蓝白色。</summary>
        private Color ResolveRingColor()
        {
            if (IsControllable)
            {
                return SelfRingColor;
            }

            if (IsTrainingDummy)
            {
                return EnemyRingColor;
            }

            var localSide = GameState.Instance != null ? GameState.Instance.TeamSide : 0;
            return TeamSide == localSide ? AllyRingColor : EnemyRingColor;
        }

        /// <summary>阵营/身份变化后刷新脚下圈颜色（供联网生成远程角色时调用）。</summary>
        public void RefreshCharacterRingColor()
        {
            if (_characterRing != null && IsInstanceValid(_characterRing))
            {
                _characterRing.SetTint(ResolveRingColor());
            }
        }

        /// <summary>头顶血条：显示当前/最大生命，受伤时渐变、低血量加速闪烁。</summary>
        private void CreateHealthBar()
        {
            var scene = GD.Load<PackedScene>("res://scenes/ui/hud/characterHealthBar.tscn");
            if (scene == null)
            {
                return;
            }

            var bar = scene.Instantiate<CanvasLayer>();
            bar.Name = "HealthBar";
            AddChild(bar);
        }

        private void CreateDizzyStars()
        {
            var scene = GD.Load<PackedScene>("res://scenes/vfx/character/dizzyStarsFx.tscn");
            if (scene == null)
            {
                return;
            }

            var stars = scene.Instantiate<Node3D>();
            stars.Name = "DizzyStars";
            AddChild(stars);
        }

        /// <summary>雪剑模型：挂在一个绕角色旋转的枢轴上，横扫时刀身沿弧线掠过。</summary>
        private void CreateSwordRig()
        {
            _swordPivot = new Node3D
            {
                Name = "SwordPivot",
                Visible = false,
                Position = new Vector3(0f, 1.02f, 0f),   // 圆心在胸口，剑柄沿半径扫过
            };

            var scene = GD.Load<PackedScene>("res://gameAsset/models/bullet/snowSword/snowSword.gltf");
            if (scene != null)
            {
                _swordModel = scene.Instantiate<Node3D>();
                _swordModel.Name = "SwordModel";
                _swordModel.Position = new Vector3(0f, 0f, 0.75f);   // 剑柄在半径 0.75m 处，绕身体扫出扇形
                _swordModel.Rotation = new Vector3(Mathf.DegToRad(90f), 0f, 0f);   // +Y → +Z（沿半径向外）
                _swordModel.Scale = Vector3.One * 1.1f;
                _swordPivot.AddChild(_swordModel);
            }

            AddChild(_swordPivot);
        }

        /// <summary>雪剑横扫：快速出现 → 沿 145° 弧线挥砍（轨迹刀光）→ 快速消失。</summary>
        private void SwingBlade(float rangeScale = 1f)
        {
            if (_swordPivot == null)
            {
                return;
            }

            CancelActiveBasicSwordSwing();
            KillSwordVisibilityTween();

            const float HalfArc = 72.5f;
            const float Windup = 0.10f;        // 前摇：拔剑/蓄势（更快起手）
            const float SweepTime = 0.20f;     // 挥砍（更快、更有爆发力）

            // 挥剑音效（随机二选一）
            PlaySfx(GD.Randf() < 0.5f ? _swordSlashSfx1 : _swordSlashSfx2);

            // 朝鼠标指向的方向转身（与射击一致）
            var aim = GetAimPoint();
            var aimDir = aim - GlobalPosition;
            aimDir.Y = 0f;
            if (aimDir.LengthSquared() > 0.0001f)
            {
                FaceTarget(aimDir.Normalized());
            }

            // 极光锁定期间不要收起浮游炮，避免打断极光表现
            if (_frostRay != null && !_frostRay.IsLocked)
            {
                _frostRay.SetEmitterVisible(false);
            }

            // 挥砍前冲：蓄力重击冲得更远
            var charge01 = Mathf.Clamp((rangeScale - 1f) / 0.45f, 0f, 1f);
            var lungeDir = new Vector3(aimDir.X, 0f, aimDir.Z);
            lungeDir = lungeDir.LengthSquared() > 0.0001f
                ? lungeDir.Normalized()
                : new Vector3(GlobalTransform.Basis.Z.X, 0f, GlobalTransform.Basis.Z.Z).Normalized();

            // 冲刺在前摇结束后才开始，保证"冲刺 75% 出手"的时序成立
            var startLunge = CreateTween();
            _swordLungeStartTween = startLunge;
            startLunge.TweenInterval(Windup);
            startLunge.TweenCallback(Callable.From(() =>
            {
                _lungeTimer = LungeTime * Mathf.Lerp(1f, 1.4f, charge01);
                _heavyLunge = charge01 > 0.5f;
                _lungeDir = lungeDir;

                // 冲刺音效（随机二选一）
                PlaySfx(GD.Randf() < 0.5f ? _swordDashSfx1 : _swordDashSfx2);
            }));

            var pivot = _swordPivot;
            var startYaw = -Mathf.DegToRad(HalfArc);           // 右前方起手（-X 侧）

            // 从前摇姿态平滑起手：不直接设角度，交给 tween 从当前值过渡
            pivot.Visible = true;
            _swordOut = true;
            _swordPoseInit = false;
            _swinging = true;   // 挥砍期间禁止待机逻辑写入姿态

            // —— 前摇：剑从无到有长出来，同时从身后拉到起手位 ——
            var tween = CreateTween();
            _swordSwingTween = tween;
            tween.SetParallel(true);
            tween.TweenProperty(pivot, "scale", Vector3.One, Windup)
                .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
            // 攻击时剑身放平；用 tween 逐渐压平，避免前摇一开始剑身角度跳变。
            tween.TweenProperty(pivot, "rotation:x", 0f, Windup)
                .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Sine);
            // 剑身从身后拉出的感觉：先把 yaw 拉回一点再扫
            tween.TweenProperty(pivot, "rotation:y", startYaw - Mathf.DegToRad(22f), Windup * 0.5f)
                .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Sine);
            tween.TweenProperty(pivot, "rotation:y", startYaw, Windup)
                .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);

            // —— 冲刺等待（角色前冲，剑尚未挥出）——
            var lungeWait = Mathf.Clamp((rangeScale - 1f) / 0.45f, 0f, 1f);
            tween.Chain().TweenInterval(LungeTime * Mathf.Lerp(1f, 1.4f, lungeWait) * 0.75f);

            // —— 挥砍 ——
            tween.Chain().TweenProperty(pivot, "rotation:y", Mathf.DegToRad(HalfArc), SweepTime)
                .SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Cubic);   // 加速甩出、末端急停

            // —— 挥砍结束：不缩小，直接进入持剑待机（缩小只在收剑时发生）——
            tween.Chain().TweenCallback(Callable.From(() =>
            {
                _swordSwingTween = null;
                _swordLungeStartTween = null;
                _swordSlashSpawnTween = null;
                _swinging = false;

                // 刀光已到达最终位置：脱离角色节点，冻结在世界坐标里，
                // 之后角色的移动/转身/收剑都不会再拖动它
                if (_activeSlash != null && IsInstanceValid(_activeSlash))
                {
                    var parent = GetParent();
                    if (parent != null)
                    {
                        _activeSlash.Reparent(parent, true);
                    }

                    _activeSlash.FadeOutNow();
                }

                _activeSlash = null;

                if (_swordPivot != null)
                {
                    // 挥完不收剑，进入持剑待机
                    _swordPivot.Visible = true;
                    _swordPivot.Scale = Vector3.One;
                    _swordOut = true;
                    _swordIdleT = 0f;
                    _swordYaw = Mathf.DegToRad(72.5f);
                    _swordPitch = 0f;
                    _swordPoseInit = true;
                }
            }));

            // 刀光在前摇结束、真正开始挥砍时才出现
            // 刀光在冲刺结束、真正进入扫击时出现，位置与判定一致
            var lunge01 = Mathf.Clamp((rangeScale - 1f) / 0.45f, 0f, 1f);
            var slashDelay = Windup + LungeTime * Mathf.Lerp(1f, 1.4f, lunge01) * 0.75f;

            var slashTimer = CreateTween();
            _swordSlashSpawnTween = slashTimer;
            slashTimer.TweenInterval(slashDelay);
            slashTimer.TweenCallback(Callable.From(() =>
            {
                _swordSlashSpawnTween = null;
                SpawnSwordSlash(rangeScale);
            }));
        }

        /// <summary>按 ApplyLunge 的逐帧速度插值模拟冲刺距离（到出手时刻为止）。</summary>
        private float PredictLungeDistance(float ratio)
        {
            var duration = LungeTime * Mathf.Lerp(1f, 1.4f, ratio) * 0.75f;
            var targetSpeed = LungeSpeed * Mathf.Lerp(1f, 1.25f, ratio);

            const float Step = 1f / 60f;
            var velocity = 0f;
            var distance = 0f;

            for (var time = 0f; time < duration; time += Step)
            {
                velocity = Mathf.Lerp(velocity, targetSpeed, 0.75f);
                distance += velocity * Step;
            }

            return distance;
        }

        private static Vector3 forward0(float yaw) => new(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));

        /// <summary>蓄力时显示近战攻击范围，半径随蓄力增长。</summary>
        private void UpdateMeleeRangeIndicator()
        {
            if (_meleeRange == null)
            {
                return;
            }

            if (!_meleeCharging)
            {
                _meleeRange.SetVisible(false);
                _meleeRange.UpdateWaveRange(false, 0f, 0f, 0f, Vector3.Zero);
                return;
            }

            var ratio = Mathf.Clamp(_meleeChargeTimer / Mathf.Max(MeleeChargeTime, 0.05f), 0f, 1f);
            var radius = MeleeRange * Mathf.Lerp(1f, 1.45f, ratio);

            // 朝向鼠标瞄准方向
            var aim = GetAimPoint() - GlobalPosition;
            aim.Y = 0f;
            var yaw = aim.LengthSquared() > 0.0001f
                ? Mathf.Atan2(aim.X, aim.Z)
                : GlobalRotation.Y;

            // 贴地
            var from = GlobalPosition + Vector3.Up * 1.2f;
            var to = GlobalPosition + Vector3.Down * 6f;
            var query = PhysicsRayQueryParameters3D.Create(from, to);
            query.CollideWithAreas = false;
            if (this is CollisionObject3D body)
            {
                query.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
            }

            var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
            var ground = hit.Count > 0
                ? new Vector3(GlobalPosition.X, ((Vector3)hit["position"]).Y + 0.03f, GlobalPosition.Z)
                : new Vector3(GlobalPosition.X, GlobalPosition.Y + 0.03f, GlobalPosition.Z);

            // 预显示扇形向瞄准方向前移（固定偏移 + 冲刺预测距离）
            var lungeDistance = PredictLungeDistance(ratio);
            // 偏移完全由实时蓄力进度推算的冲刺距离决定，不再使用固定值
            var forwardOffset = lungeDistance;
            var sectorCenter = ground + forward0(yaw) * forwardOffset;
            _meleeRange.UpdateRange(true, radius, yaw, sectorCenter);

            // 蓄满时额外显示剑气飞行范围
            var full = ratio >= 0.999f;
            var forward = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
            // 剑气从冲刺后的位置生成（复用上面算好的 lungeDistance）
            var waveStart = ground + forward * (0.9f + lungeDistance);
            // 剑气实际可见范围：飞行约 0.55s（6m）、弯月有效宽度约 4.2m
            _meleeRange.UpdateWaveRange(full, 6.0f, 4.2f, yaw, waveStart);
        }

        /// <summary>冰冻射线开火动画：上半身定格在远程攻击末帧，下半身按速度行走。</summary>
        private void UpdateFrostRayFiringAnim()
        {
            if (_frostRay == null || _anims == null)
            {
                return;
            }

            if (_perfectFreezeSpell != null)
            {
                StopLowerBodyAnimation();
                return;
            }

            var state = _frostRay.State;
            var active = state is FrostRay.RayState.Startup or FrostRay.RayState.Firing
                or FrostRay.RayState.UltimateAim or FrostRay.RayState.Ultimate;

            if (!active)
            {
                if (_frostFiringAnim)
                {
                    _frostFiringAnim = false;
                    _frostUpperMode = null;

                    if (_lowerAnims != null)
                    {
                        _lowerAnims.Stop();
                    }

                    // 翻滚/挥砍中不要用 Idle 覆盖当前动作
                    if (_rollTimer <= 0f && !_swinging)
                    {
                        _anims.Play("Idle", 0.2f);
                        _currentClip = "Idle";
                    }

                    _frostUpperClip = null;
                }

                return;
            }

            EnsureLowerBodyPlayer();
            EnsureFrostFreezeRatio();

            // 极光开始前 0.5s 就切到远程攻击动作，让姿态在极光启动时已就位；
            // 普通蓄能/开火仍播蓄力动作
            var ultimateSoon = state == FrostRay.RayState.UltimateAim && _frostRay.UltimateAimRemaining <= 0.5f;
            var mode = state == FrostRay.RayState.Ultimate || ultimateSoon ? "attack" : "charge";

            if (!_frostFiringAnim || _frostUpperMode != mode)
            {
                _frostFiringAnim = true;
                _frostUpperMode = mode;

                if (mode == "charge")
                {
                    _frostUpperClip = EnsureFilteredClip("Charge", "frostChargeUpper", keepLowerBody: false);
                    _anims.Play(_frostUpperClip, 0.10f);
                    _currentClip = "Charge";
                }
                else
                {
                    _frostUpperClip = EnsureFilteredClip("RangedAttack", "rangedUpper", keepLowerBody: false);
                    _anims.Play(_frostUpperClip, 0.12f);
                    _currentClip = "RangedAttack";
                }
            }

            // 开火阶段：定格在配置的"双手前伸"帧；蓄能阶段保持循环
            if (mode == "attack" && _frostUpperClip != null && _anims.CurrentAnimation == _frostUpperClip)
            {
                var anim = _anims.GetAnimation(_frostUpperClip);
                if (anim != null)
                {
                    var end = Mathf.Max((float)anim.Length * _frostFreezeRatio, 0f);
                    if (_anims.CurrentAnimationPosition >= end)
                    {
                        _anims.Seek(end, true);
                        _anims.Pause();
                    }
                }
            }

            // 极光（含启动前 0.5s）：下半身彻底停住
            if (mode == "attack")
            {
                if (_lowerAnims != null && _lowerAnims.IsPlaying())
                {
                    _lowerAnims.Stop();
                }

                return;
            }

            // 普通开火：下半身动画随速度与"朝向↔移动方向"夹角变化
            var velocity2D = new Vector2(Velocity.X, Velocity.Z);
            var hspeed = velocity2D.Length();
            var running = hspeed > Mathf.Max(MoveSpeed, 0.1f) * 0.55f;
            var lower = EnsureFilteredClip(running ? "Run" : "Walk",
                running ? "frostRunLower" : "frostWalkLower", keepLowerBody: true);

            if (_lowerAnims.CurrentAnimation != lower)
            {
                _lowerAnims.Play(lower, 0.12f);
            }

            // 角色正面为 +Z
            var facing = new Vector2(GlobalTransform.Basis.Z.X, GlobalTransform.Basis.Z.Z);
            var dir2D = velocity2D.LengthSquared() > 0.0001f ? velocity2D.Normalized() : facing.Normalized();
            var dot = facing.LengthSquared() > 0.0001f ? facing.Normalized().Dot(dir2D) : 1f;

            var baseScale = Mathf.Clamp(hspeed / Mathf.Max(MoveSpeed, 0.1f) * 1.4f, 0.35f, 1.7f);

            if (dot < -0.35f)
            {
                // 背对移动方向：倒放动画（后退步）
                _lowerAnims.SpeedScale = -baseScale * 1.1f;
            }
            else if (Mathf.Abs(dot) < 0.5f)
            {
                // 侧向移动：步幅减半
                _lowerAnims.SpeedScale = baseScale * 0.65f;
            }
            else
            {
                _lowerAnims.SpeedScale = baseScale;
            }
        }

        private string _frostUpperClip;
        private string _frostUpperMode;

        /// <summary>近战蓄力循环动画：站立全身蓄力；移动时下半身走路、上半身保持蓄力。</summary>
        private void UpdateMeleeChargeAnim()
        {
            if (_perfectFreezeSpell != null)
            {
                StopLowerBodyAnimation();
                return;
            }

            if (!_meleeCharging || _swinging || _anims == null || _charging || _rollTimer > 0f)
            {
                return;   // 翻滚时让翻滚动画优先，不要被蓄力姿势覆盖
            }

            if (!IsOnFloor())
            {
                // 空中：下半身不再跑步，改为悬浮的腿部动作
                if (_lowerAnims != null && _lowerAnims.IsPlaying())
                {
                    var floatLower = EnsureFilteredClip("Float", "floatLower", keepLowerBody: true);
                    if (_lowerAnims.CurrentAnimation != floatLower)
                    {
                        _lowerAnims.Play(floatLower, 0.15f);
                    }
                }

                // 悬浮中蓄力：播蓄力动画而不是悬浮动画（悬浮本身不中断）
                if (_hovering && _currentClip != "Charge")
                {
                    PlayChargeAnim();
                }

                if (_hovering)
                {
                    _anims.SpeedScale = 0.55f;
                }

                return;
            }

            var hspeed = new Vector2(Velocity.X, Velocity.Z).Length();
            var moving = hspeed > 0.25f;

            if (!moving)
            {
                if (_lowerAnims != null && _lowerAnims.IsPlaying())
                {
                    _lowerAnims.Stop();
                }

                if (_currentClip != "Charge")
                {
                    PlayChargeAnim();
                }

                _anims.SpeedScale = 0.55f;
                return;
            }

            EnsureLowerBodyPlayer();

            // 上半身：蓄力（去掉下半身骨骼轨迹）
            var upperName = EnsureFilteredClip("Charge", "chargeUpper", keepLowerBody: false);
            if (_anims.CurrentAnimation != upperName)
            {
                _anims.Play(upperName, 0.10f);
            }

            _anims.SpeedScale = 0.8f;

            // 下半身：按当前速度选择 Walk / Run（只保留下半身骨骼轨迹）
            var runThreshold = Mathf.Max(MoveSpeed, 0.1f) * 0.55f;
            var sourceClip = hspeed > runThreshold ? "Run" : "Walk";
            var lowerName = EnsureFilteredClip(sourceClip, sourceClip == "Run" ? "runLower" : "walkLower", keepLowerBody: true);
            if (_lowerAnims.CurrentAnimation != lowerName)
            {
                _lowerAnims.Play(lowerName, 0.10f);
            }

            _lowerAnims.SpeedScale = Mathf.Clamp(hspeed / Mathf.Max(MoveSpeed, 0.1f) * 1.5f, 0.7f, 1.7f);
            _currentClip = "Charge";
        }

        /// <summary>蓄力时上半身的轻微摆动：挂在 AnimationPlayer 下，确保在动画之后写入骨骼。</summary>
        private void EnsureChargeSway()
        {
            if (_chargeSway != null || _anims == null || !IsInstanceValid(_anims))
            {
                return;
            }

            Skeleton3D skeleton = null;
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

            var bone = skeleton.FindBone("J_Bip_C_Spine");
            if (bone < 0)
            {
                bone = skeleton.FindBone("J_Bip_C_Chest");
            }

            if (bone < 0)
            {
                bone = 0;
            }

            _chargeSway = new BoneSway
            {
                Name = "ChargeSway",
                Skeleton = skeleton,
                BoneIndex = bone,
                Amplitude = 1.4f,
                Speed = 1.6f,
                Active = false,
            };

            // 作为 AnimationPlayer 的子节点，处理顺序排在动画之后
            _anims.AddChild(_chargeSway);
        }

        /// <summary>创建承载下半身动画的第二个 AnimationPlayer。</summary>
        private void EnsureLowerBodyPlayer()
        {
            if (_lowerAnims != null || _anims == null)
            {
                return;
            }

            _lowerAnims = new AnimationPlayer { Name = "LowerBodyAnims" };

            // 必须和主 AnimationPlayer 同父，RootNode 的相对路径才一致
            var parent = _anims.GetParent();
            (parent ?? this).AddChild(_lowerAnims);
            _lowerAnims.RootNode = _anims.RootNode;
        }

        /// <summary>复制一份动画，按骨骼名筛选出上半身或下半身轨迹，返回可播放的动画路径。</summary>
        private string EnsureFilteredClip(string sourceName, string targetName, bool keepLowerBody)
        {
            var key = targetName;
            if (_filteredClips.TryGetValue(key, out var cached))
            {
                return cached;
            }

            var source = _anims.GetAnimation(sourceName);
            if (source == null)
            {
                return sourceName;
            }

            var dup = (Animation)source.Duplicate();
            dup.ResourceName = targetName;

            for (var i = 0; i < dup.GetTrackCount(); i++)
            {
                var path = dup.TrackGetPath(i).ToString().ToLowerInvariant();
                var isLower = IsLowerBodyBone(path);
                dup.TrackSetEnabled(i, keepLowerBody ? isLower : !isLower);
            }

            var library = new AnimationLibrary();
            library.AddAnimation(targetName, dup);

            var playback = $"{targetName}/{targetName}";
            if (keepLowerBody)
            {
                _lowerAnims.AddAnimationLibrary(targetName, library);
            }
            else
            {
                _anims.AddAnimationLibrary(targetName, library);
            }

            _filteredClips[key] = playback;
            return playback;
        }

        /// <summary>
        /// 复制一份完整动画并注册到主 AnimationPlayer。与同内容的原动画交叉淡入时，可从头播放而不产生姿态硬切。
        /// </summary>
        private string EnsureFullClip(string sourceName, string targetName)
        {
            if (_filteredClips.TryGetValue(targetName, out var cached))
            {
                return cached;
            }

            if (_anims == null || !_anims.HasAnimation(sourceName))
            {
                return sourceName;
            }

            var source = _anims.GetAnimation(sourceName);
            if (source == null)
            {
                return sourceName;
            }

            var duplicate = (Animation)source.Duplicate();
            duplicate.ResourceName = targetName;
            var library = new AnimationLibrary();
            library.AddAnimation(targetName, duplicate);
            _anims.AddAnimationLibrary(targetName, library);

            var playback = $"{targetName}/{targetName}";
            _filteredClips[targetName] = playback;
            return playback;
        }

        private static bool IsLowerBodyBone(string path)
        {
            return path.Contains("upperleg") || path.Contains("lowerleg")
                || path.Contains("thigh") || path.Contains("shin")
                || path.Contains("foot") || path.Contains("toebase")
                || path.Contains("calf") || path.Contains("leg");
        }


        /// <summary>蓄力时提前亮剑：进入持剑待机姿态，作为攻击预兆。</summary>
        private void ShowSwordIdle()
        {
            if (_swordPivot == null || _swordOut)
            {
                return;
            }

            KillSwordVisibilityTween();
            // 从当前大小继续淡入，避免中途切换动作时先缩小再放大的跳变。
            var startScale = _swordPivot.Visible && _swordPivot.Scale.X > 0.01f
                ? _swordPivot.Scale.X
                : 0.01f;
            _swordPivot.Visible = true;
            _swordPivot.Scale = Vector3.One * startScale;
            _swordOut = true;
            _swordPoseInit = false;

            _swordVisibilityTween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            _swordVisibilityTween.TweenProperty(_swordPivot, "scale", Vector3.One, 0.16f);
        }

        /// <summary>收起雪剑（使用其它攻击时调用）。</summary>
        private void SheatheSword(bool force = false)
        {
            // 近战蓄力期间默认不收剑；冰冻射线激活时强制收起
            if (_meleeCharging && !force)
            {
                return;
            }

            CancelActiveBasicSwordSwing();

            if (!_swordOut || _swordPivot == null)
            {
                return;
            }

            KillSwordVisibilityTween();
            _swordOut = false;
            _swordVisibilityTween = CreateTween().SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);
            _swordVisibilityTween.TweenProperty(_swordPivot, "scale", Vector3.One * 0.01f, 0.12f);
            _swordVisibilityTween.TweenCallback(Callable.From(() =>
            {
                if (_swordPivot != null && !_swordOut)
                {
                    _swordPivot.Visible = false;
                }
            }));
        }

        private void KillSwordVisibilityTween()
        {
            if (_swordVisibilityTween != null && _swordVisibilityTween.IsValid())
            {
                _swordVisibilityTween.Kill();
            }

            _swordVisibilityTween = null;
        }

        private void KillSwordSwingTweens()
        {
            if (_swordSwingTween != null && _swordSwingTween.IsValid())
            {
                _swordSwingTween.Kill();
            }

            if (_swordLungeStartTween != null && _swordLungeStartTween.IsValid())
            {
                _swordLungeStartTween.Kill();
            }

            if (_swordSlashSpawnTween != null && _swordSlashSpawnTween.IsValid())
            {
                _swordSlashSpawnTween.Kill();
            }

            _swordSwingTween = null;
            _swordLungeStartTween = null;
            _swordSlashSpawnTween = null;
        }

        /// <summary>被收剑/其他动作打断时终止普攻挥剑链，让刀光淡出而不是在后续动作里凭空出现。</summary>
        private void CancelActiveBasicSwordSwing()
        {
            var hadActiveSwing = (_swordSwingTween != null && _swordSwingTween.IsValid())
                || (_swordLungeStartTween != null && _swordLungeStartTween.IsValid())
                || (_swordSlashSpawnTween != null && _swordSlashSpawnTween.IsValid());
            KillSwordSwingTweens();
            if (!hadActiveSwing)
            {
                return;
            }

            _swinging = false;
            if (_activeSlash != null && IsInstanceValid(_activeSlash))
            {
                var parent = GetParent();
                if (parent != null)
                {
                    _activeSlash.Reparent(parent, true);
                }

                _activeSlash.FadeOutNow();
            }

            _activeSlash = null;
        }

        /// <summary>持剑待机：剑放在右手侧，跑动时向下倾斜像拖着剑跑；姿态变化走插值。</summary>
        private void UpdateSwordIdle(float dt)
        {
            if (!_swordOut || _swinging || _swordPivot == null || !_swordPivot.Visible)
            {
                return;
            }

            _swordIdleT += dt;

            var speed = new Vector2(Velocity.X, Velocity.Z).Length();
            var running = IsOnFloor() && speed > 0.6f;
            var airborne = !IsOnFloor();

            // —— 目标姿态 ——
            // 待机：剑在右手边、接近水平；跑动：剑尖向下拖；空中：剑尖上抬
            // yaw≈0 时刀刃指向角色背后，剑柄在右手后方
            var targetYaw = Mathf.DegToRad(-138f);   // 剑柄停在右后方，剑尖指向身后
            // 正值会让剑尖上抬，因此跑动用负值让刀尖斜向下拖地
            var targetPitch = running ? Mathf.DegToRad(20f) : Mathf.DegToRad(6f);
            if (airborne)
            {
                targetPitch = Mathf.DegToRad(-16f);
            }

            if (!_swordPoseInit)
            {
                _swordYaw = _swordPivot.Rotation.Y;
                _swordPitch = _swordPivot.Rotation.X;
                _swordPoseInit = true;
            }

            // 平滑过渡，消除跳变
            var k = Mathf.Clamp(dt * 9f, 0f, 1f);
            _swordYaw = Mathf.LerpAngle(_swordYaw, targetYaw, k);
            _swordPitch = Mathf.LerpAngle(_swordPitch, targetPitch, k);

            // —— 叠加摆动 ——
            float freq = running ? 7.0f : 1.6f;
            float swayAmp = running ? 0.12f : 0.05f;
            float bobAmp = running ? 0.03f : 0.01f;

            var sway = Mathf.Sin(_swordIdleT * freq) * swayAmp;
            var bob = Mathf.Sin(_swordIdleT * freq * 2f) * bobAmp;

            var rotation = new Vector3(_swordPitch, _swordYaw + sway, 0f);
            var targetPos = _swordHomePos + new Vector3(0f, bob + (airborne ? 0.05f : 0f), 0f);
            var position = _swordPivot.Position.Lerp(targetPos, k);

            // —— 蓄力抖动：幅度随蓄力进度增强，蓄满时高频微颤 ——
            if (_meleeCharging)
            {
                var ratio = Mathf.Clamp(_meleeChargeTimer / Mathf.Max(MeleeChargeTime, 0.05f), 0f, 1f);
                var ease = ratio * ratio;                          // 蓄满才明显
                var amp = Mathf.Lerp(0.15f, 0.9f, ease);           // 抖幅（度）
                var shakeFreq = Mathf.Lerp(7f, 13f, ease);         // 低频、缓慢颤动
                var t2 = _swordIdleT * shakeFreq;

                // 用两个低频正弦相乘，产生有节奏的"呼吸式"颤动，而不是高频乱抖
                var organic = Mathf.Sin(t2) * (0.6f + 0.4f * Mathf.Sin(t2 * 0.31f));

                rotation.X += organic * Mathf.DegToRad(amp);
                rotation.Y += Mathf.Sin(t2 * 0.87f + 1.1f) * Mathf.DegToRad(amp * 0.7f);
                rotation.Z += Mathf.Sin(t2 * 0.73f + 2.3f) * Mathf.DegToRad(amp * 0.9f);

                position += new Vector3(
                    Mathf.Sin(t2 * 0.93f) * 0.0012f * amp,
                    Mathf.Sin(t2 * 0.81f + 0.7f) * 0.0010f * amp,
                    Mathf.Sin(t2 * 1.07f + 1.9f) * 0.0012f * amp);

                // —— 有规律的"心跳"式脉动：每拍开头一次快速抖动，随后衰减 ——
                var beatPeriod = Mathf.Lerp(0.52f, 0.30f, ratio);                       // 蓄满后心跳更快
                var beatPhase = Mathf.PosMod(_meleeChargeTimer, beatPeriod) / beatPeriod;
                var beatPulse = Mathf.Exp(-beatPhase * 5f);                            // 0..1，每拍衰减
                var beatAmp = Mathf.Lerp(0.35f, 1.2f, ratio) * beatPulse;              // 抖动幅度

                rotation.Z += Mathf.Sin(_swordIdleT * 26f) * Mathf.DegToRad(beatAmp);
                rotation.X += Mathf.Sin(_swordIdleT * 22f + 0.5f) * Mathf.DegToRad(beatAmp * 0.6f);
                position.Y += Mathf.Sin(_swordIdleT * 24f) * 0.004f * beatAmp;
            }

            _swordPivot.Rotation = rotation;
            _swordPivot.Position = position;
        }

        /// <summary>实例化刀光，圆心与剑的枢轴重合。</summary>
        private void SpawnSwordSlash(float rangeScale = 1f)
        {
            var slashScene = GD.Load<PackedScene>("res://scenes/vfx/weapon/snowSwordSlash.tscn");
            if (slashScene == null || _swordPivot == null)
            {
                return;
            }

            var slash = slashScene.Instantiate<Node3D>();
            AddChild(slash);
            slash.Position = _swordPivot.Position;
            slash.Rotation = Vector3.Zero;   // 水平平砍，跟随角色

            // 蓄力重击：刀光整体放大，范围与判定一致
            if (rangeScale > 1.001f)
            {
                slash.Scale = Vector3.One * rangeScale;
            }

            _activeSlash = slash as SwordSlashArc;
        }


        private void CreateReticle()
        {
            var texture = GD.Load<Texture2D>("res://gameAsset/textures/ui/hud/hud_lockon_reticle_white.png");
            if (texture == null) return;
            var layer = new CanvasLayer { Name = "AimLayer" };
            AddChild(layer);
            _reticle = new TextureRect { Texture = texture, Size = new Vector2(64, 64), MouseFilter = Control.MouseFilterEnum.Ignore };
            layer.AddChild(_reticle);
        }

        private void UpdateReticle()
        {
            if (_reticle == null)
            {
                return;
            }

            _reticle.Position = GetViewport().GetMousePosition() - _reticle.Size / 2f;

            var mouse = GetViewport().GetMousePosition();

            if (_rangedRing != null)
            {
                _rangedRing.GlobalPosition = mouse - _rangedRing.Size / 2f;
            }

            if (_meleeRing != null)
            {
                _meleeRing.GlobalPosition = mouse - _meleeRing.Size / 2f;
            }

            var state = ReticleState();
            if (state != _reticleState)
            {
                _reticleState = state;
                ApplyReticleState(state);
            }

            if (state == 0)
            {
                _reticle.Rotation += 0.9f * (float)GetProcessDeltaTime();   // 空瞄缓慢旋转
            }
        }

        /// <summary>光标下方是空瞄(0)/身体(1)/头部(2)/可锁定冰壶(3)。</summary>
        private int ReticleState()
        {
            return FindMouseHoverTarget()?.State ?? 0;
        }

        private void ApplyReticleState(int state)
        {
            _reticleTween?.Kill();
            _reticle.PivotOffset = _reticle.Size / 2f;

            switch (state)
            {
                case 1:   // 身体：弹性放大回原尺寸 + 金色
                    _reticle.Modulate = new Color(1f, 0.86f, 0.45f);
                    _reticleTween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
                    _reticleTween.TweenProperty(_reticle, "scale", new Vector2(1.45f, 1.45f), 0.12f);
                    _reticleTween.TweenProperty(_reticle, "scale", Vector2.One, 0.28f)
                        .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Elastic);
                    break;

                case 2:   // 头部：放大后缩到 0.8 + 亮红
                    _reticle.Modulate = new Color(1f, 0.25f, 0.25f);
                    _reticleTween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
                    _reticleTween.TweenProperty(_reticle, "scale", new Vector2(1.5f, 1.5f), 0.1f);
                    _reticleTween.TweenProperty(_reticle, "scale", new Vector2(0.8f, 0.8f), 0.22f)
                        .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
                    break;

                case 3:   // 可锁定冰壶：冰蓝放大回弹
                    _reticle.Modulate = new Color(0.52f, 0.89f, 1f);
                    _reticleTween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
                    _reticleTween.TweenProperty(_reticle, "scale", new Vector2(1.35f, 1.35f), 0.1f);
                    _reticleTween.TweenProperty(_reticle, "scale", Vector2.One, 0.2f)
                        .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
                    break;

                default:  // 空瞄：绿色
                    _reticle.Modulate = new Color(0.45f, 1f, 0.55f);
                    _reticleTween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
                    _reticleTween.TweenProperty(_reticle, "scale", Vector2.One, 0.15f);
                    break;
            }
        }

        /// <summary>用雪花贴图做公告板粒子网格（喷气用）。</summary>
        private static QuadMesh CreateSnowflakeQuad()
        {
            var material = new StandardMaterial3D
            {
                AlbedoTexture = GD.Load<Texture2D>("res://gameAsset/textures/ui/icons/icon_snowflake_white.png"),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                EmissionEnabled = true,
                Emission = new Color(0.75f, 0.92f, 1f),
                EmissionEnergyMultiplier = 3.5f,
                AlbedoColor = new Color(1f, 1f, 1f),
            };
            return new QuadMesh { Size = new Vector2(0.16f, 0.16f), Material = material };
        }

        /// <summary>二段跳脚底气流（CPUParticles3D，兼容性更好）。</summary>
        private void PlayJumpBurst()
        {
            var particles = new CpuParticles3D
            {
                Name = "JumpBurst",
                OneShot = true,
                Explosiveness = 1f,
                Amount = 20,
                Lifetime = 0.45f,
                Emitting = false,
                LocalCoords = false,
                Position = new Vector3(0f, 0.1f, 0f),
                Direction = Vector3.Down,
                Spread = 55f,
                InitialVelocityMin = 2.2f,
                InitialVelocityMax = 4.2f,
                Gravity = new Vector3(0f, -3f, 0f),
                ScaleAmountMin = 0.4f,
                ScaleAmountMax = 0.9f,
                Color = new Color(0.86f, 0.95f, 1f, 0.95f),
                Mesh = CreateSnowflakeQuad(),
            };
            AddChild(particles);
            particles.Restart();
            particles.Emitting = true;

            var cleanup = CreateTween();
            cleanup.TweenInterval(1.2f);
            cleanup.TweenCallback(Callable.From(() => { if (IsInstanceValid(particles)) particles.QueueFree(); }));
        }

        private void PlayAttackAnim(string clip, float animLength, float blend = 0.22f)
        {
            if (_anims == null || !_anims.HasAnimation(clip)) return;
            _currentClip = clip;
            _anims.SpeedScale = Mathf.Max(animLength / Mathf.Max(AttackLockTime, 0.05f), 0.2f);
            _anims.Play(clip, blend);   // 蓄力/待机切到攻击时更柔和，避免姿态跳变
        }

        private void PlayClip(string clip)
        {
            if (_anims == null || _currentClip == clip || !_anims.HasAnimation(clip)) return;
            var from = _anims.CurrentAnimation;
            if (!string.IsNullOrEmpty(from) && from != clip && _anims.HasAnimation(from))
            {
                _anims.SetBlendTime(from, clip, ClipBlend);
            }

            _currentClip = clip;
            _anims.SpeedScale = clip == "Roll" ? _rollAnimSpeed : 1f;
            _anims.Play(clip, ClipBlend);
        }

        [Signal] public delegate void MeleePerformedEventHandler();
        [Signal] public delegate void SkillPerformedEventHandler(int index);
        [Signal] public delegate void SpellCastEventHandler();
        [Signal] public delegate void ItemUsedEventHandler();

        public event System.Action OnMeleePerformed;
        public event System.Action<int> OnSkillPerformed;
        public event System.Action OnSpellCast;

        /// <summary>全局符卡释放事件：场景内任何玩家或人偶释放符卡时广播给战斗 HUD。</summary>
        public static event System.Action<PlayerController, string> SpellCastBroadcast;

        /// <summary>符卡释放的全局入口：触发顿帧并广播播报。网络层收到远程释放消息后也可调用。</summary>
        public static void NotifySpellCastBroadcast(PlayerController caster, string spellId)
        {
            SpellCastHitStop.Play();
            SpellCastBroadcast?.Invoke(caster, spellId);
        }

        public event System.Action OnItemUsed;
        public event System.Action<float> OnPowerChanged;
        public event System.Action OnItemGranted;
        public event System.Action<float> OnSpellBlocked;
        public event System.Action<int> OnSpellCastPowered;
        public event System.Action<int> OnSpellSwitched;
    }
}
