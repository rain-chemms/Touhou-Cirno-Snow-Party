using Godot;
using System.Collections.Generic;
using CirnoSnowParty.Core;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 训练室人偶 Bot 控制器：通过 PlayerController 的虚拟输入接口驱动同一套移动/蓄力/攻击逻辑，
    /// 因此受击硬直、取消链、禁止动作等规则对 Bot 同样生效。
    /// </summary>
    public partial class TrainingBot : Node
    {
        public PlayerController Actor { get; private set; }
        public Node3D Target { get; set; }

        /// <summary>是否瞄准并攻击目标（含按住蓄力的远程/近战攻击）。</summary>
        public bool AttackEnabled { get; set; }

        /// <summary>是否移动与跳跃（含短暂长按悬浮）。</summary>
        public bool MoveEnabled { get; set; }

        private bool _chargedAttackEnabled = true;

        /// <summary>是否使用蓄力攻击（远程满蓄发射导弹、近战满蓄释放剑气）；关闭后只进行普通攻击。</summary>
        public bool ChargedAttackEnabled
        {
            get => _chargedAttackEnabled;
            set
            {
                if (_chargedAttackEnabled == value)
                {
                    return;
                }

                _chargedAttackEnabled = value;
                if (!value && Actor != null && IsInstanceValid(Actor))
                {
                    ReleaseAttack();
                    Actor.CancelBotCharge();
                    _attackKind = AttackKind.None;
                    _attackHoldTimer = 0f;
                }
            }
        }

        public string RangedWeapon { get; private set; } = "snowball";
        public string MeleeWeapon { get; private set; } = "snowSword";
        /// <summary>符卡模式：auto 会依据自身 P 点与战局自动选择，也可指定单张符卡或 none。</summary>
        public string Spell { get; private set; } = "auto";

        /// <summary>自动模式下 AI 可以选择的符卡池。</summary>
        public string[] SpellPool { get; set; } = { "iceShardBurst", "perfectFreeze" };

        private const float SpellCastRange = 8.5f;

        private enum AttackKind
        {
            None,
            Ranged,
            Melee,
        }

        private AttackKind _attackKind = AttackKind.None;
        private float _attackHoldTimer;
        private float _attackCooldown;
        // Bot 自身的技能决策间隔，不是技能冷却；必杀技本体只受灵力限制。
        private float _skillCooldown = 1.5f;
        private int _lastUltimateSlot = -1;

        private float _jumpTimer = 1.2f;
        private float _jumpHoldTimer;
        private float _strafeTimer = 1.5f;
        private float _strafeDirection = 1f;
        private float _dodgeCooldown;
        private PowerPickup3D _chasedPickup;

        /// <summary>Bot主动寻找并拾取附近P点的最大搜索距离。</summary>
        [Export] public float PickupSearchRadius { get; set; } = 14f;

        private readonly RandomNumberGenerator _rng = new();

        public override void _Ready()
        {
            Actor = GetParent<PlayerController>();
            Target ??= GetTree().GetFirstNodeInGroup("player") as Node3D;
            _rng.Randomize();

            Actor.SetBotControl(true);
            Actor.BotSetLoadout(RangedWeapon, MeleeWeapon, ResolveLoadoutSpell(Spell));
            Actor.BotSetAimPoint(Target != null ? Target.GlobalPosition + Vector3.Up : Actor.GlobalPosition + Vector3.Forward);
        }

        public void SetLoadout(string rangedId, string meleeId, string spellId)
        {
            RangedWeapon = string.IsNullOrEmpty(rangedId) ? "snowball" : rangedId;
            MeleeWeapon = string.IsNullOrEmpty(meleeId) ? "snowSword" : meleeId;
            Spell = string.IsNullOrEmpty(spellId) ? "none" : spellId;

            if (Actor != null && IsInstanceValid(Actor))
            {
                Actor.BotSetLoadout(RangedWeapon, MeleeWeapon, ResolveLoadoutSpell(Spell));
            }
        }

        /// <summary>归位/受击后清理 Bot 的蓄力与移动指令，避免保留旧输入。</summary>
        public void ResetState()
        {
            ReleaseAttack();
            _attackKind = AttackKind.None;
            _attackHoldTimer = 0f;
            _attackCooldown = 0f;
            _jumpTimer = 1.2f;
            _jumpHoldTimer = 0f;
            _strafeTimer = 1.5f;
            _skillCooldown = 1.5f;
            _lastUltimateSlot = -1;
            _dodgeCooldown = 0f;
            _chasedPickup = null;

            if (Actor != null && IsInstanceValid(Actor))
            {
                Actor.BotSetMoveInput(Vector2.Zero);
                Actor.BotSetJumpHeld(false);
            }
        }

        public override void _PhysicsProcess(double delta)
        {
            if (Actor == null || !IsInstanceValid(Actor))
            {
                return;
            }

            var dt = (float)delta;

            if (Target == null || !IsInstanceValid(Target))
            {
                Target = GetTree().GetFirstNodeInGroup("player") as Node3D;
            }

            if (!IsInstanceValid(Target) || !Actor.CanUseBotInput)
            {
                Actor.BotSetMoveInput(Vector2.Zero);
                Actor.BotSetJumpHeld(false);
                ReleaseAttack();
                _attackKind = AttackKind.None;
                return;
            }

            _dodgeCooldown = Mathf.Max(0f, _dodgeCooldown - dt);

            var toTarget = Target.GlobalPosition - Actor.GlobalPosition;
            var flat = new Vector3(toTarget.X, 0f, toTarget.Z);
            var distance = flat.Length();

            // 瞄准胸口高度，与玩家用鼠标压住受击盒时的瞄准点一致
            Actor.BotSetAimPoint(Target.GlobalPosition + Vector3.Up * 1.0f);

            if (AttackEnabled)
            {
                UpdateAttack(dt, distance);
            }
            else
            {
                ReleaseAttack();
                _attackKind = AttackKind.None;
            }

            if (MoveEnabled)
            {
                TryDodgeProjectiles();
                UpdateMovement(dt, flat, distance);
            }
            else
            {
                Actor.BotSetMoveInput(Vector2.Zero);
                Actor.BotSetJumpHeld(false);
                _jumpHoldTimer = 0f;
            }
        }

        private void UpdateAttack(float dt, float distance)
        {
            _attackCooldown -= dt;
            _skillCooldown -= dt;

            // 翻滚躲避期间不开始新的蓄力/攻击；翻滚前已经主动取消当前蓄力
            if (Actor.IsRolling)
            {
                return;
            }

            // 必杀技或符卡执行期间停止普通攻击输入，避免 Bot 用基础攻击取消自己的技能。
            if (Actor.IsUltimateActive || Actor.IsSpellActionActive)
            {
                if (_attackKind != AttackKind.None)
                {
                    Actor.CancelBotCharge();
                }
                ReleaseAttack();
                _attackKind = AttackKind.None;
                _attackHoldTimer = 0f;
                return;
            }

            // 必杀技无冷却、只受灵力限制；只要装备的必杀技已经可用就优先释放，
            // 即使 Bot 当前正按着普通攻击蓄力，也允许其打断基础攻击来用必杀技。
            if (!ShouldPrioritizeSpell() && TryCastUltimate(distance))
            {
                _attackCooldown = _rng.RandfRange(0.35f, 0.75f);
                return;
            }

            var frostRay = RangedWeapon == "frostRay";

            // 非冰冻射线关闭蓄力时：直接普通攻击，不按住蓄力
            if (!ChargedAttackEnabled && !frostRay)
            {
                if (_attackKind != AttackKind.None)
                {
                    ReleaseAttack();
                    Actor.CancelBotCharge();
                    _attackKind = AttackKind.None;
                    _attackHoldTimer = 0f;
                }

                if (_attackCooldown > 0f)
                {
                    return;
                }

                if (TryCastBotSkillAction(distance))
                {
                    _attackCooldown = _rng.RandfRange(0.55f, 1.15f);
                    return;
                }

                if (distance < 3.4f && _rng.Randf() < 0.55f)
                {
                    Actor.TryMelee(0f);
                }
                else
                {
                    Actor.BotFireRanged();
                }

                _attackCooldown = _rng.RandfRange(0.55f, 1.15f);
                return;
            }

            if (_attackKind != AttackKind.None)
            {
                _attackHoldTimer += dt;
                if (_attackHoldTimer >= GetAttackHoldTime())
                {
                    ReleaseAttack();
                    _attackKind = AttackKind.None;
                    _attackCooldown = _rng.RandfRange(0.55f, 1.15f);
                }

                return;
            }

            if (_attackCooldown > 0f)
            {
                return;
            }

            if (TryCastBotSkillAction(distance))
            {
                _attackCooldown = _rng.RandfRange(0.55f, 1.15f);
                return;
            }

            if (distance < 3.4f && _rng.Randf() < 0.55f)
            {
                if (ChargedAttackEnabled)
                {
                    _attackKind = AttackKind.Melee;
                    _attackHoldTimer = 0f;
                    Actor.BotSetMeleeHeld(true);
                }
                else
                {
                    // 冰冻射线只关闭了蓄力极光，近战仍可直接普通攻击
                    Actor.TryMelee(0f);
                    _attackCooldown = _rng.RandfRange(0.55f, 1.15f);
                }
            }
            else
            {
                _attackKind = AttackKind.Ranged;
                _attackHoldTimer = 0f;
                Actor.BotSetAttackHeld(true);
            }
        }

        private float GetAttackHoldTime()
        {
            if (_attackKind == AttackKind.Melee)
            {
                return 0.62f;
            }

            if (RangedWeapon == "frostRay")
            {
                // 极光需要约 2.9s 才能充满（0.45s 启动 + 2.38s 蓄能）
                return ChargedAttackEnabled ? 3.05f : 0.7f;
            }

            return 0.8f;
        }

        /// <summary>
        /// Bot 的技能决策：低血量或被近战威胁时优先符卡保命，其余时候优先使用小/大必杀技，
        /// 再用符卡和普通攻击填充空档。两种必杀技均按当前玩家装备的 SmallUltimateId / BigUltimateId 选取。
        /// </summary>
        private bool TryCastBotSkillAction(float distance)
        {
            if (Actor == null || !IsInstanceValid(Actor))
            {
                return false;
            }

            if (ShouldPrioritizeSpell())
            {
                if (TryCastSpell(distance))
                {
                    return true;
                }

                return TryCastUltimate(distance);
            }

            if (TryCastUltimate(distance))
            {
                return true;
            }

            return TryCastSpell(distance);
        }

        private bool ShouldPrioritizeSpell()
        {
            if (Actor == null || !IsInstanceValid(Actor))
            {
                return false;
            }

            if (Actor.Health <= Actor.MaxHealth * 0.45f)
            {
                return true;
            }

            var targetActor = Target as PlayerController;
            return targetActor != null && !targetActor.IsDead
                && (targetActor.IsMeleeAttacking || targetActor.IsMeleeCharging);
        }

        /// <summary>按当前装备和距离选择 Q/E，成功开始一次必杀技后返回 true。</summary>
        private bool TryCastUltimate(float distance)
        {
            if (Actor == null || !IsInstanceValid(Actor) || !Actor.CanUseBotInput)
            {
                return false;
            }

            if (_skillCooldown > 0f || Actor.IsRolling || Actor.IsUltimateActive || Actor.IsSpellActionActive)
            {
                return false;
            }

            var targetActor = Target as PlayerController;
            if (targetActor != null && (targetActor.IsDead || targetActor.IsInvulnerable))
            {
                return false;
            }

            var small = UltimateCatalog.Get(Actor.SmallUltimateId);
            var big = UltimateCatalog.Get(Actor.BigUltimateId);
            var canUseSmall = small != null && CanBotCastUltimate(small, distance);
            var canUseBig = big != null && CanBotCastUltimate(big, distance);
            if (!canUseSmall && !canUseBig)
            {
                return false;
            }

            int slot;
            if (!canUseSmall)
            {
                slot = 1;
            }
            else if (!canUseBig)
            {
                slot = 0;
            }
            else
            {
                // 两个槽都可用时交替释放，确保 Bot 会真正使用当前装备的两套必杀技；
                // 首次使用从大必杀技开始，避免小必杀技先把灵力花光后大必杀技一直排不上。
                slot = _lastUltimateSlot <= 0 ? 1 : 0;
            }

            if (TryBotUltimateSlot(slot))
            {
                return true;
            }

            var fallbackSlot = 1 - slot;
            var fallbackOk = fallbackSlot == 0 ? canUseSmall : canUseBig;
            if (fallbackOk && TryBotUltimateSlot(fallbackSlot))
            {
                return true;
            }

            // 失败可能只是时机/姿态问题，短暂等待后再试，不套用完整技能间隔。
            _skillCooldown = 0.35f;
            return false;
        }

        private bool TryBotUltimateSlot(int slot)
        {
            if (!Actor.TryUltimateSkill(slot))
            {
                return false;
            }

            _lastUltimateSlot = slot;
            _skillCooldown = _rng.RandfRange(3.0f, 5.0f);
            ReleaseAttack();
            _attackKind = AttackKind.None;
            _attackHoldTimer = 0f;
            return true;
        }

        private bool CanBotCastUltimate(UltimateDefinition definition, float distance)
        {
            if (Actor == null || !IsInstanceValid(Actor))
            {
                return false;
            }

            if (Actor.Mana < definition.ManaCost)
            {
                return false;
            }

            if (!definition.CanCastInAir && !Actor.IsOnFloor())
            {
                return false;
            }

            return distance <= UltimateAiRange(definition.Id);
        }

        private float UltimateAiRange(string id)
        {
            return id switch
            {
                "freezingMist" => (Actor.PowerLevel >= 3 ? 4.8f : 3.2f) * 0.92f,
                "swordSnowMachine" => 6.5f,
                "iceSpikes" => 8.5f,
                "knightKick" => 18f,
                "iceCurl" => 12f,
                "iceFragment" => 18f,
                "freezingBeam" => 26f,
                "snowColumnMachine" => 16f,
                _ => 6.5f,
            };
        }

        private string ResolveLoadoutSpell(string spellMode)
        {
            if (spellMode != "auto")
            {
                return string.IsNullOrEmpty(spellMode) ? "none" : spellMode;
            }

            if (SpellPool != null)
            {
                foreach (var spellId in SpellPool)
                {
                    if (!string.IsNullOrEmpty(spellId) && spellId != "none")
                    {
                        return spellId;
                    }
                }
            }

            return "none";
        }

        /// <summary>
        /// 尝试释放符卡。手动模式只验证 P 点与距离；
        /// auto 模式再结合自身血量、P 等级、距离、目标状态和周围敌人数做选择。
        /// </summary>
        private bool TryCastSpell(float distance)
        {
            if (Actor == null || !IsInstanceValid(Actor) || !Actor.CanUseBotInput)
            {
                return false;
            }

            if (Spell == "none" || Actor.IsRolling || Actor.IsSpellActionActive)
            {
                return false;
            }

            if (distance > SpellCastRange)
            {
                return false;
            }

            var targetActor = Target as PlayerController;
            if (targetActor != null && (targetActor.IsDead || targetActor.IsInvulnerable))
            {
                return false;
            }

            var spellId = Spell == "auto"
                ? ChooseAutoSpell(distance, targetActor)
                : Spell;
            if (string.IsNullOrEmpty(spellId) || spellId == "none")
            {
                return false;
            }

            if (Actor.Power + 0.0001f < PlayerController.GetSpellPowerCost(spellId))
            {
                return false;
            }

            if (!Actor.BotTrySpell(spellId))
            {
                return false;
            }

            return true;
        }

        private string ChooseAutoSpell(float distance, PlayerController target)
        {
            if (Actor == null || !IsInstanceValid(Actor))
            {
                return "none";
            }

            var power = Actor.Power;
            if (power + 0.0001f < 2f)
            {
                return "none";
            }

            var canFreeze = power + 0.0001f >= 3f;
            var targetDazed = target != null && target.IsDazed;
            var targetLowHealth = target != null && target.Health <= target.MaxHealth * 0.35f;
            var targetThreatening = target != null && (target.IsMeleeAttacking || target.IsMeleeCharging);
            var targetClose = distance <= 3.8f;
            var selfLowHealth = Actor.Health <= Actor.MaxHealth * 0.45f;
            var nearbyHostiles = CountHostilesNear(Actor.GlobalPosition, 6f);

            // 目标已经被控住时，优先用较便宜的冰晶爆发输出；不再用完美冻结延长控制。
            if (targetDazed)
            {
                return "iceShardBurst";
            }

            // 完美冻结是保命/反打符卡：近身威胁、自身体力低、近身或多敌时优先。
            if (canFreeze && (targetThreatening || selfLowHealth))
            {
                return "perfectFreeze";
            }

            if (targetLowHealth)
            {
                return "iceShardBurst";
            }

            if (canFreeze && (targetClose || nearbyHostiles >= 2))
            {
                return "perfectFreeze";
            }

            // P 等级达到 4 时完美冻结的雪球数量和伤害最高，中距离也值得释放。
            if (canFreeze && Actor.PowerLevel >= 4 && distance <= 6.5f)
            {
                return "perfectFreeze";
            }

            return distance <= SpellCastRange ? "iceShardBurst" : "none";
        }

        private int CountHostilesNear(Vector3 center, float radius)
        {
            if (Actor == null || !IsInstanceValid(Actor))
            {
                return 0;
            }

            var count = 0;
            var radiusSquared = radius * radius;
            foreach (var group in new[] { "player", "trainingDummy" })
            {
                foreach (var node in GetTree().GetNodesInGroup(group))
                {
                    if (node is not PlayerController other || other == Actor || !IsInstanceValid(other)
                        || other.IsDead || !IsMeleeEnemy(other))
                    {
                        continue;
                    }

                    var delta = other.GlobalPosition - center;
                    delta.Y = 0f;
                    if (delta.LengthSquared() <= radiusSquared)
                    {
                        count++;
                    }
                }
            }

            return count;
        }

        /// <summary>
        /// 扫描飞向自己的雪球/雪导弹：预测最近会合点，若会进入身体范围则向弹道垂直方向翻滚。
        /// 翻滚只由移动开关控制，且带冷却，避免持续无敌或连续乱滚。
        /// </summary>
        private readonly struct DodgeThreat
        {
            public readonly Vector3 Position;
            public readonly Vector3 Velocity;
            public readonly Vector3 Acceleration;
            public readonly float Radius;
            public readonly float Time;
            public readonly bool RequiresMovement;

            public DodgeThreat(
                Vector3 position,
                Vector3 velocity,
                Vector3 acceleration,
                float radius,
                float time,
                bool requiresMovement)
            {
                Position = position;
                Velocity = velocity;
                Acceleration = acceleration;
                Radius = radius;
                Time = time;
                RequiresMovement = requiresMovement;
            }
        }

        /// <summary>
        /// 扫描所有进入 projectile 组的子弹，预测最近会合点。
        /// 完美冻结雪球的飞行/解冻阶段、普通雪球、雪导弹和剑气都会纳入判断；
        /// 冻结中的完美冻结雪球暂不移动，不当作飞行中的威胁。
        /// </summary>
        private void TryDodgeProjectiles()
        {
            if (_dodgeCooldown > 0f || Actor == null || !IsInstanceValid(Actor) || Actor.IsRolling
                || Actor.IsUltimateActive || Actor.IsSpellActionActive)
            {
                return;
            }

            var actorCenter = Actor.GlobalPosition + Vector3.Up * 1.0f;
            var threats = new List<DodgeThreat>();

            foreach (var node in GetTree().GetNodesInGroup("projectile"))
            {
                if (node is not Node3D projectile || !IsInstanceValid(projectile)
                    || projectile is not IBotDodgeThreat dodge || !dodge.IsThreatActive)
                {
                    continue;
                }

                if (dodge.Shooter == Actor)
                {
                    continue;
                }

                AddProjectileThreat(dodge, ref threats, actorCenter);
            }

            if (threats.Count == 0)
            {
                return;
            }

            var direction = ChooseDodgeDirection(actorCenter, threats);
            if (direction.LengthSquared() < 0.0001f)
            {
                return;
            }

            if (TryDodgeRoll(new Vector2(direction.X, direction.Z)))
            {
                // 多颗子弹同时压制时更频繁地重新判断，避免第一次翻滚后立刻吃第二颗。
                _dodgeCooldown = threats.Count >= 2
                    ? _rng.RandfRange(0.38f, 0.60f)
                    : _rng.RandfRange(0.55f, 0.85f);
            }
        }

        private static void AddProjectileThreat(IBotDodgeThreat dodge, ref List<DodgeThreat> threats, Vector3 actorCenter)
        {
            if (dodge.ThreatVelocity.LengthSquared() < 0.0001f
                && dodge.ThreatAcceleration.LengthSquared() < 0.0001f)
            {
                return;
            }

            var distanceSquared = GetClosestApproachDistanceSquared(dodge, actorCenter, out var closestTime);
            if (distanceSquared > dodge.ThreatRadius * dodge.ThreatRadius)
            {
                return;
            }

            threats.Add(new DodgeThreat(
                dodge.ThreatPosition,
                dodge.ThreatVelocity,
                dodge.ThreatAcceleration,
                dodge.ThreatRadius,
                closestTime,
                dodge.RequiresMovementToAvoid));
        }

        private static float GetClosestApproachDistanceSquared(IBotDodgeThreat threat, Vector3 center, out float closestTime)
        {
            var origin = threat.ThreatPosition;
            var velocity = threat.ThreatVelocity;
            var acceleration = threat.ThreatAcceleration;
            var horizon = Mathf.Clamp(threat.ThreatHorizon, 0.15f, 1.2f);
            var samples = Mathf.Max(8, Mathf.CeilToInt(horizon / 0.025f));

            closestTime = 0f;
            var closestDistanceSquared = (center - origin).LengthSquared();
            var previousTime = 0f;
            var previousPosition = origin;

            for (var i = 1; i <= samples; i++)
            {
                var time = horizon * i / samples;
                var position = origin + velocity * time + acceleration * (0.5f * time * time);
                var segment = position - previousPosition;
                var segmentLengthSquared = segment.LengthSquared();
                var u = segmentLengthSquared > 0.000001f
                    ? Mathf.Clamp((center - previousPosition).Dot(segment) / segmentLengthSquared, 0f, 1f)
                    : 0f;
                var candidate = previousPosition + segment * u;
                var distanceSquared = (candidate - center).LengthSquared();
                if (distanceSquared < closestDistanceSquared)
                {
                    closestDistanceSquared = distanceSquared;
                    closestTime = previousTime + (time - previousTime) * u;
                }

                previousTime = time;
                previousPosition = position;
            }

            return closestDistanceSquared;
        }

        private Vector3 ChooseDodgeDirection(Vector3 actorCenter, List<DodgeThreat> threats)
        {
            var primary = threats[0];
            foreach (var threat in threats)
            {
                if (threat.Time < primary.Time)
                {
                    primary = threat;
                }
            }

            var travel = new Vector3(primary.Velocity.X, 0f, primary.Velocity.Z);
            if (travel.LengthSquared() < 0.0001f)
            {
                travel = new Vector3(primary.Acceleration.X, 0f, primary.Acceleration.Z);
            }

            Vector3 fallbackDirection;
            if (travel.LengthSquared() >= 0.0001f)
            {
                travel = travel.Normalized();
                fallbackDirection = new Vector3(-travel.Z, 0f, travel.X)
                    * (_strafeDirection >= 0f ? 1f : -1f);
            }
            else
            {
                fallbackDirection = actorCenter - primary.Position;
                fallbackDirection.Y = 0f;
            }

            if (fallbackDirection.LengthSquared() < 0.0001f)
            {
                fallbackDirection = Vector3.Right;
            }

            fallbackDirection = fallbackDirection.Normalized();
            var rollDistance = Actor != null ? Actor.RollDistance : 3.4f;
            var rollTime = Actor != null ? Mathf.Max(Actor.RollTime, 0.05f) : 0.38f;

            var directions = new Vector3[8];
            var baseYaw = Mathf.Atan2(fallbackDirection.X, fallbackDirection.Z);
            for (var i = 0; i < directions.Length; i++)
            {
                var yaw = baseYaw + i * Mathf.Pi / 4f;
                directions[i] = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
            }

            var bestDirection = fallbackDirection;
            var bestScore = float.NegativeInfinity;
            foreach (var direction in directions)
            {
                var score = float.PositiveInfinity;
                foreach (var threat in threats)
                {
                    // 普通子弹在翻滚期间会穿过无敌目标；导弹爆炸范围仍需真正离开。
                    if (threat.Time <= rollTime && !threat.RequiresMovement)
                    {
                        continue;
                    }

                    var moveFraction = Mathf.Clamp(threat.Time / rollTime, 0f, 1f);
                    var botPosition = actorCenter + direction * (rollDistance * moveFraction);
                    var projectilePosition = threat.Position
                        + threat.Velocity * threat.Time
                        + threat.Acceleration * (0.5f * threat.Time * threat.Time);
                    var clearance = projectilePosition.DistanceTo(botPosition) - threat.Radius;
                    if (clearance < score)
                    {
                        score = clearance;
                    }
                }

                if (float.IsPositiveInfinity(score))
                {
                    score = 0f;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestDirection = direction;
                }
            }

            return bestDirection;
        }

        /// <summary>
        /// Bot 的翻滚统一入口：先松开并取消当前远程/近战蓄力，再开始翻滚，
        /// 这样翻滚真正用于“打断蓄力躲避伤害”，翻滚结束后不会继续旧蓄力。
        /// </summary>
        private bool TryDodgeRoll(Vector2 direction)
        {
            if (Actor == null || !IsInstanceValid(Actor) || !Actor.CanBotRoll)
            {
                return false;
            }

            if (direction.LengthSquared() < 0.0001f)
            {
                return false;
            }

            ReleaseAttack();
            if (Actor.IsCharging || Actor.IsMeleeCharging)
            {
                Actor.CancelBotCharge();
            }

            _attackKind = AttackKind.None;
            _attackHoldTimer = 0f;
            return Actor.BotRequestRoll(direction);
        }

        /// <summary>寻找正在蓄力近战或已经挥出近战的敌人；返回最近的威胁与该敌人是否已出招。</summary>
        private PlayerController FindMeleeThreat(out bool attacking)
        {
            attacking = false;
            if (Actor == null || !IsInstanceValid(Actor))
            {
                return null;
            }

            PlayerController best = null;
            var bestDistance = float.MaxValue;

            foreach (var group in new[] { "player", "trainingDummy" })
            {
                foreach (var node in GetTree().GetNodesInGroup(group))
                {
                    if (node is not PlayerController pc || pc == Actor || !IsInstanceValid(pc) || pc.IsDead || pc.IsDazed)
                    {
                        continue;
                    }

                    if (!IsMeleeEnemy(pc))
                    {
                        continue;
                    }

                    if (!pc.IsMeleeAttacking && !pc.IsMeleeCharging)
                    {
                        continue;
                    }

                    var delta = pc.GlobalPosition - Actor.GlobalPosition;
                    delta.Y = 0f;
                    var distance = delta.Length();

                    // 考虑蓄力近战的攻击范围和前冲位移，留出反应余量
                    var threatRange = pc.MeleeRange * 1.45f + 2.0f;
                    if (distance > threatRange || distance >= bestDistance)
                    {
                        continue;
                    }

                    best = pc;
                    bestDistance = distance;
                    attacking = pc.IsMeleeAttacking;
                }
            }

            return best;
        }

        private bool IsMeleeEnemy(PlayerController other)
        {
            if (other == null || other == Actor)
            {
                return false;
            }

            // 训练室的两侧：可操控玩家与训练人偶 Bot 互为敌人
            if (Actor.IsTrainingDummy || other.IsTrainingDummy)
            {
                return true;
            }

            return other.TeamSide != Actor.TeamSide;
        }

        /// <summary>寻找搜索范围内最近的有效3D P点；没有时返回 null。</summary>
        private PowerPickup3D FindNearestPickup()
        {
            if (Actor == null || !IsInstanceValid(Actor))
            {
                return null;
            }

            if (_chasedPickup != null && IsInstanceValid(_chasedPickup) && _chasedPickup.IsAvailableForPickup)
            {
                var chaseDelta = _chasedPickup.GlobalPosition - Actor.GlobalPosition;
                chaseDelta.Y = 0f;
                if (chaseDelta.LengthSquared() <= PickupSearchRadius * PickupSearchRadius)
                {
                    return _chasedPickup;
                }
            }

            _chasedPickup = null;
            var bestDistanceSquared = PickupSearchRadius * PickupSearchRadius;

            foreach (var node in GetTree().GetNodesInGroup("powerPickup"))
            {
                if (node is not PowerPickup3D pickup || !IsInstanceValid(pickup) || !pickup.IsAvailableForPickup)
                {
                    continue;
                }

                var delta = pickup.GlobalPosition - Actor.GlobalPosition;
                delta.Y = 0f;
                var distanceSquared = delta.LengthSquared();
                if (distanceSquared > bestDistanceSquared)
                {
                    continue;
                }

                // 被地形/墙体隔开的情况不在这里处理；当前场景为开阔训练室，直接按距离选择
                bestDistanceSquared = distanceSquared;
                _chasedPickup = pickup;
            }

            return _chasedPickup;
        }

        private bool ShouldCloseForFreezingMist(float distance)
        {
            if (Actor == null || !IsInstanceValid(Actor) || Actor.IsUltimateActive || Actor.IsSpellActionActive)
            {
                return false;
            }

            if (_skillCooldown > 0f || Actor.SmallUltimateId != "freezingMist")
            {
                return false;
            }

            var definition = UltimateCatalog.Get(Actor.SmallUltimateId);
            if (definition == null || Actor.Mana < definition.ManaCost)
            {
                return false;
            }

            var targetActor = Target as PlayerController;
            if (targetActor != null && (targetActor.IsDead || targetActor.IsInvulnerable))
            {
                return false;
            }

            return distance > UltimateAiRange(definition.Id);
        }

        private void UpdateMovement(float dt, Vector3 flatToTarget, float distance)
        {
            _jumpHoldTimer -= dt;
            if (_jumpHoldTimer <= 0f)
            {
                Actor.BotSetJumpHeld(false);
            }

            var dir = flatToTarget.LengthSquared() > 0.0001f ? flatToTarget.Normalized() : Vector3.Zero;
            _strafeTimer -= dt;
            if (_strafeTimer <= 0f)
            {
                _strafeDirection = _strafeDirection > 0f ? -1f : 1f;
                _strafeTimer = _rng.RandfRange(1.4f, 2.8f);
            }

            Vector3 desired;

            // 近战威胁优先于捡P点：先观察敌人是否在蓄力近战/已经挥刀
            var meleeThreat = FindMeleeThreat(out var meleeAttacking);
            if (meleeThreat != null)
            {
                var away = Actor.GlobalPosition - meleeThreat.GlobalPosition;
                away.Y = 0f;
                if (away.LengthSquared() > 0.01f)
                {
                    desired = away.Normalized();
                }
                else
                {
                    desired = new Vector3(-dir.Z, 0f, dir.X) * _strafeDirection;
                }

                if (desired.LengthSquared() < 0.0001f)
                {
                    desired = -dir;
                }

                var threatDistance = new Vector2(
                    Actor.GlobalPosition.X - meleeThreat.GlobalPosition.X,
                    Actor.GlobalPosition.Z - meleeThreat.GlobalPosition.Z).Length();

                // 已经出刀就立刻翻滚；近战蓄力到中途且距离很近时也提前翻滚
                var chargingTooClose = meleeThreat.IsMeleeCharging
                    && meleeThreat.MeleeChargeRatio >= 0.35f
                    && threatDistance <= meleeThreat.MeleeRange * 1.25f;

                if (_dodgeCooldown <= 0f && (meleeAttacking || chargingTooClose))
                {
                    if (TryDodgeRoll(new Vector2(desired.X, desired.Z)))
                    {
                        _dodgeCooldown = _rng.RandfRange(0.7f, 1.0f);
                    }
                }
            }
            else if (ShouldCloseForFreezingMist(distance))
            {
                // 冷冻冰雾是以自身为中心的近身范围技：准备释放时主动贴近目标，避免一直站在半径外。
                desired = dir;
            }
            else
            {
                // 优先追向附近能被拾取的3D P点；拾取判定由 PowerPickup3D 自动完成
                var pickup = FindNearestPickup();
                if (pickup != null)
                {
                    var toPickup = pickup.GlobalPosition - Actor.GlobalPosition;
                    toPickup.Y = 0f;
                    desired = toPickup.LengthSquared() > 0.01f ? toPickup.Normalized() : Vector3.Zero;
                }
                else if (distance > 6.5f)
                {
                    desired = dir;
                }
                else if (distance < 2.4f)
                {
                    desired = -dir;
                }
                else
                {
                    // 保持中距离时横向绕圈，避免站桩
                    desired = new Vector3(-dir.Z, 0f, dir.X) * _strafeDirection;
                }
            }

            if (desired.LengthSquared() > 0.0001f)
            {
                Actor.BotSetMoveInput(new Vector2(desired.X, desired.Z));
            }
            else
            {
                Actor.BotSetMoveInput(Vector2.Zero);
            }

            // 技能释放期间不插入新的跳跃/悬浮指令，避免在必杀技或符卡中制造多余动作。
            if (!Actor.IsUltimateActive && !Actor.IsSpellActionActive)
            {
                _jumpTimer -= dt;
                if (_jumpTimer <= 0f)
                {
                    _jumpTimer = _rng.RandfRange(1.8f, 3.4f);
                    Actor.BotRequestJump();
                    Actor.BotSetJumpHeld(true);
                    _jumpHoldTimer = 0.45f;   // 长按片刻，触发跳跃后的悬浮
                }
            }
        }

        private void ReleaseAttack()
        {
            if (Actor == null || !IsInstanceValid(Actor))
            {
                return;
            }

            Actor.BotSetAttackHeld(false);
            Actor.BotSetMeleeHeld(false);
        }
    }
}
