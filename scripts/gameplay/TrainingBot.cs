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
            if (distance > 6.5f)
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
