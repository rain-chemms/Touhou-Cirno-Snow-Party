using Godot;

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
        public string Spell { get; private set; } = "iceShardBurst";

        private enum AttackKind
        {
            None,
            Ranged,
            Melee,
        }

        private AttackKind _attackKind = AttackKind.None;
        private float _attackHoldTimer;
        private float _attackCooldown;
        private float _skillCooldown = 1.5f;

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
            Actor.BotSetLoadout(RangedWeapon, MeleeWeapon, Spell);
            Actor.BotSetAimPoint(Target != null ? Target.GlobalPosition + Vector3.Up : Actor.GlobalPosition + Vector3.Forward);
        }

        public void SetLoadout(string rangedId, string meleeId, string spellId)
        {
            RangedWeapon = string.IsNullOrEmpty(rangedId) ? "snowball" : rangedId;
            MeleeWeapon = string.IsNullOrEmpty(meleeId) ? "snowSword" : meleeId;
            Spell = string.IsNullOrEmpty(spellId) ? "none" : spellId;

            if (Actor != null && IsInstanceValid(Actor))
            {
                Actor.BotSetLoadout(RangedWeapon, MeleeWeapon, Spell);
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

                TryCastSkill(distance);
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

            TryCastSkill(distance);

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

        private void TryCastSkill(float distance)
        {
            // 偶尔穿插技能/符卡；这些仍走 PlayerController.TrySkill/TrySpell 的同一个后摇取消链
            if (_skillCooldown > 0f || distance >= 6.5f)
            {
                return;
            }

            _skillCooldown = _rng.RandfRange(4.0f, 7.0f);
            var roll = _rng.RandiRange(0, 2);
            if (roll == 0)
            {
                Actor.TrySkill1();
            }
            else if (roll == 1)
            {
                Actor.TrySkill2();
            }
            else if (Spell != "none")
            {
                Actor.TrySpell();
            }
        }

        /// <summary>
        /// 扫描飞向自己的雪球/雪导弹：预测最近会合点，若会进入身体范围则向弹道垂直方向翻滚。
        /// 翻滚只由移动开关控制，且带冷却，避免持续无敌或连续乱滚。
        /// </summary>
        private void TryDodgeProjectiles()
        {
            if (_dodgeCooldown > 0f || Actor == null || !IsInstanceValid(Actor) || Actor.IsRolling)
            {
                return;
            }

            var actorCenter = Actor.GlobalPosition + Vector3.Up * 1.0f;
            var found = false;
            var closestTime = float.MaxValue;
            var threateningVelocity = Vector3.Zero;

            foreach (var node in GetTree().GetNodesInGroup("projectile"))
            {
                if (node is not Node3D projectile || !IsInstanceValid(projectile))
                {
                    continue;
                }

                Vector3 position;
                Vector3 velocity;
                PlayerController shooter;
                var isSwordWave = false;

                if (projectile is Snowball ball)
                {
                    shooter = ball.Shooter;
                    position = ball.GlobalPosition;
                    velocity = ball.Velocity;
                }
                else if (projectile is SnowMissile missile)
                {
                    shooter = missile.Shooter;
                    position = missile.GlobalPosition;
                    velocity = missile.CurrentVelocity;
                }
                else if (projectile is SnowSwordWave wave)
                {
                    // 剑气判定是一条较宽的弧形盒，不能按普通子弹的细弹道半径判断
                    shooter = wave.Shooter;
                    position = wave.GlobalPosition;
                    velocity = wave.CurrentVelocity;
                    isSwordWave = true;
                }
                else
                {
                    continue;
                }

                if (shooter == Actor)
                {
                    continue;
                }

                var relative = actorCenter - position;
                var speedSquared = velocity.LengthSquared();
                if (speedSquared < 0.01f)
                {
                    continue;
                }

                var timeToClosest = relative.Dot(velocity) / speedSquared;
                var horizon = isSwordWave ? 0.75f : 0.6f;
                if (timeToClosest <= 0f || timeToClosest > horizon)
                {
                    continue;
                }

                var closestPoint = position + velocity * timeToClosest;
                var threatRadius = isSwordWave ? 2.4f : 1.05f;
                if (closestPoint.DistanceTo(actorCenter) > threatRadius)
                {
                    continue;
                }

                if (timeToClosest < closestTime)
                {
                    closestTime = timeToClosest;
                    threateningVelocity = velocity;
                    found = true;
                }
            }

            if (!found)
            {
                return;
            }

            var travel = new Vector3(threateningVelocity.X, 0f, threateningVelocity.Z);
            if (travel.LengthSquared() < 0.0001f)
            {
                return;
            }

            // 向弹道水平法线方向翻滚；用当前横移方向决定往哪一侧
            travel = travel.Normalized();
            var dodgeDirection = new Vector3(-travel.Z, 0f, travel.X) * (_strafeDirection >= 0f ? 1f : -1f);
            if (TryDodgeRoll(new Vector2(dodgeDirection.X, dodgeDirection.Z)))
            {
                _dodgeCooldown = _rng.RandfRange(0.7f, 1.0f);
            }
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

            _jumpTimer -= dt;
            if (_jumpTimer <= 0f)
            {
                _jumpTimer = _rng.RandfRange(1.8f, 3.4f);
                Actor.BotRequestJump();
                Actor.BotSetJumpHeld(true);
                _jumpHoldTimer = 0.45f;   // 长按片刻，触发跳跃后的悬浮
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
