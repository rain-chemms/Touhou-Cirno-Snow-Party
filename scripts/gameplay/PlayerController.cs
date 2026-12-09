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
        [Export] public float JumpVelocity { get; set; } = 6.2f;
        [Export] public float Gravity { get; set; } = 18f;
        [Export] public float HoverGravityScale { get; set; } = 0.25f;
        [Export] public float HoverMaxTime { get; set; } = 2.0f;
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
        [Export] public float AttackMoveSpeedScale { get; set; } = 0.3f;
        [Export] public float AimOffsetMax { get; set; } = 3.2f;
        [Export] public float AimYawMax { get; set; } = 2.0f;
        [Export] public float AimPitchMax { get; set; } = 1.2f;
        [Export] public float AimOffsetSmooth { get; set; } = 8f;
        [Export] public float MaxHealth { get; set; } = 100f;
        [Export] public float MaxMana { get; set; } = 100f;
        [Export] public float MaxStamina { get; set; } = 100f;
        [Export] public NodePath CameraPath { get; set; } = new NodePath("../Camera3D");

        public float Health { get; private set; }
        public float Mana { get; private set; } = 100f;
        public float Stamina { get; private set; } = 100f;
        public bool IsInvulnerable => _rollTimer > 0f;
        public float ItemCharges { get; private set; } = 3f;

        private const float ClipBlend = 0.28f;

        private AnimationPlayer _anims;
        private Camera3D _camera;
        private PackedScene _snowballScene;
        private TextureRect _reticle;
        private Tween _reticleTween;
        private ChargeRing _chargeRing;
        private float _chargeTimer;
        private bool _charging;
        private PackedScene _missileScene;
        private int _reticleState = -1;   // -1 未初始化, 0 空瞄, 1 身体, 2 头部
        private MeshInstance3D _meleeBlade;
        private Vector3 _cameraOffset;
        private Vector3 _cameraBaseRotation;
        private Vector2 _aimRotOffset;
        private Vector3 _aimOffset;
        private string _currentClip = "";

        private int _jumpsUsed;
        private bool _hovering;
        private bool _hoverBlocked;
        private float _hoverTimer;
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
        private float _skill1Timer;
        private float _skill2Timer;
        private float _spellTimer;
        private float _rangedAnimLength = 0.5f;
        private float _meleeAnimLength = 0.5f;

        public override void _Ready()
        {
            InputBindings.EnsureDefaults();
            AddToGroup("player");
            Health = MaxHealth;

            _anims = FindChild("AnimationPlayer", true, false) as AnimationPlayer;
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
            CreateMeleeBlade();
            CreateReticle();
            PlayClip("Idle");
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
            TickTimers(dt);
            PollMouse();

            if (_rollTimer > 0f)
            {
                UpdateRoll(dt);
            }
            else
            {
                HandleMovement(dt);
                HandleVertical(dt);
            }

            MoveAndSlide();
            FollowCamera(dt);
            UpdateReticle();
        }

        private void TickTimers(float dt)
        {
            _cooldown -= dt;
            _attackLock = Mathf.Max(0f, _attackLock - dt);

            // 蓄力进度累积与准星环刷新
            if (_charging)
            {
                _chargeTimer += dt;
                if (_chargeRing != null)
                {
                    _chargeRing.Progress = Mathf.Clamp(_chargeTimer / Mathf.Max(ChargeTime, 0.05f), 0f, 1f);
                }
            }
            _meleeTimer = Mathf.Max(0f, _meleeTimer - dt);
            _skill1Timer = Mathf.Max(0f, _skill1Timer - dt);
            _skill2Timer = Mathf.Max(0f, _skill2Timer - dt);
            _spellTimer = Mathf.Max(0f, _spellTimer - dt);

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

            if (!_hovering)
            {
                Mana = Mathf.Min(MaxMana, Mana + 12f * dt);
            }

            Stamina = Mathf.Min(MaxStamina, Stamina + 18f * dt);
            HandleAbilities();
        }

        private void HandleMovement(float dt)
        {
            var input = new Vector2(Input.GetAxis("moveLeft", "moveRight"), Input.GetAxis("moveUp", "moveDown"));
            if (input.LengthSquared() < 0.01f)
            {
                input = new Vector2(
                    (Input.IsKeyPressed(Key.D) ? 1f : 0f) - (Input.IsKeyPressed(Key.A) ? 1f : 0f),
                    (Input.IsKeyPressed(Key.S) ? 1f : 0f) - (Input.IsKeyPressed(Key.W) ? 1f : 0f));
            }

            var direction = new Vector3(input.X, 0f, input.Y);
            var attacking = _attackLock > 0f;
            var speed = (Input.IsActionPressed("sneak") ? SneakSpeed : MoveSpeed) * _speedScale;
            if (_charging)
            {
                // 蓄力完成：彻底定身；蓄力中：大幅减速
                speed *= _chargeTimer >= ChargeTime ? 0f : ChargeMoveSpeedScale;
            }
            if (attacking)
            {
                speed *= AttackMoveSpeedScale;
            }

            if (direction.LengthSquared() > 0.01f)
            {
                direction = direction.Normalized();
                var desired = new Vector3(direction.X * speed, 0f, direction.Z * speed);
                var accel = new Vector3(Velocity.X, 0f, Velocity.Z).MoveToward(desired, MoveAcceleration * dt);
                Velocity = new Vector3(accel.X, Velocity.Y, accel.Z);

                if (!attacking)
                {
                    var targetYaw = Mathf.Atan2(direction.X, direction.Z);
                    var yawDiff = Mathf.Wrap(targetYaw - Rotation.Y, -Mathf.Pi, Mathf.Pi);
                    Rotation = new Vector3(0f, Rotation.Y + yawDiff * Mathf.Clamp(dt * 12f, 0f, 1f), 0f);
                }

                if (IsOnFloor() && _attackLock <= 0f && !_charging)
                {
                    PlayClip(Input.IsActionPressed("sneak") ? "Sneak" : "Run");
                }
            }
            else
            {
                var slowed = new Vector3(Velocity.X, 0f, Velocity.Z).MoveToward(Vector3.Zero, MoveFriction * dt);
                Velocity = new Vector3(slowed.X, Velocity.Y, slowed.Z);
                if (IsOnFloor() && _attackLock <= 0f && !_charging)
                {
                    PlayClip(Input.IsActionPressed("sneak") ? "Sneak" : "Idle");
                }
            }


            // 潜行动画速度跟随实际移动速度；几乎静止时定格当前帧
            if (Input.IsActionPressed("sneak") && IsOnFloor() && _attackLock <= 0f && _anims != null)
            {
                var hspeed = new Vector2(Velocity.X, Velocity.Z).Length();
                _anims.SpeedScale = hspeed < 0.12f
                    ? 0f
                    : Mathf.Clamp(hspeed / Mathf.Max(SneakSpeed, 0.1f), 0.3f, 1.4f) * SneakAnimSpeed;
            }

            if (Input.IsActionJustPressed("roll"))
            {
                StartRoll(direction);
            }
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
            }

            HandleVertical(dt);
        }

        private void StartRoll(Vector3 direction)
        {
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
        }

        private void HandleVertical(float dt)
        {
            // 蓄力期间禁止跳跃与悬浮，只保留重力
            if (_charging)
            {
                _hovering = false;
                _hoverBlocked = true;
                if (IsOnFloor())
                {
                    _jumpsUsed = 0;
                }

                Velocity += new Vector3(0f, -Gravity * dt, 0f);
                return;
            }

            var jumpPressed = Input.IsActionJustPressed("jump");
            var jumpHeld = Input.IsActionPressed("jump");

            if (jumpPressed)
            {
                if (IsOnFloor())
                {
                    _jumpsUsed = 1;
                    Velocity = new Vector3(Velocity.X, JumpVelocity, Velocity.Z);
                    PlayClip("Jump");
                }
                else if (_jumpsUsed < 2)
                {
                    _jumpsUsed = 2;
                    Velocity = new Vector3(Velocity.X, JumpVelocity * 0.92f, Velocity.Z);
                    PlayClip("Jump");
                    PlayJumpBurst();
                }
            }

            if (!jumpHeld)
            {
                _hoverBlocked = false;
            }

            if (!IsOnFloor() && jumpHeld && !_hoverBlocked && Velocity.Y < 1.0f && _hoverTimer < HoverMaxTime && Mana > 0f)
            {
                if (!_hovering)
                {
                    PlayClip("Float");
                }

                _hovering = true;
                _hoverTimer += dt;
                Mana -= HoverManaPerSecond * dt;
                Velocity = new Vector3(Velocity.X, 0f, Velocity.Z);
                if (Mana <= 0f)
                {
                    Mana = 0f;
                    _hovering = false;
                    PlayClip("Jump");
                }
            }
            else
            {
                if (_hovering)
                {
                    PlayClip(IsOnFloor() ? "Idle" : "Jump");
                }

                _hovering = false;
                Velocity += new Vector3(0f, -Gravity * dt, 0f);
            }

            if (IsOnFloor())
            {
                _jumpsUsed = 0;
                _hoverTimer = 0f;
                _hoverBlocked = false;
                if (_hovering)
                {
                    _hovering = false;
                    PlayClip("Idle");
                }
            }
        }

        // ---------------------------------------------------------------- 攻击

        private void HandleAbilities()
        {
            if (Input.IsActionJustPressed("skill1")) TrySkill1();
            if (Input.IsActionJustPressed("skill2")) TrySkill2();
            if (Input.IsActionJustPressed("spell")) TrySpell();
            if (Input.IsActionJustPressed("item")) TryItem();
        }

        public void TryMelee()
        {
            if (_meleeTimer > 0f || Stamina < 8f) return;
            if (!BeginAction("melee", AttackLockTime)) return;

            _meleeTimer = 0.45f;
            Stamina -= 8f;
            PlayAttackAnim("MeleeAttack", _meleeAnimLength);
            SwingBlade();
            DoMeleeHit();
            OnMeleePerformed?.Invoke();
        }

        public void TrySkill1()
        {
            if (_skill1Timer > 0f || Mana < 20f) return;
            if (!BeginAction("skill1", AttackLockTime)) return;
            _skill1Timer = 4f;
            Mana -= 20f;
            PlayAttackAnim("RangedAttack", _rangedAnimLength);
            OnSkillPerformed?.Invoke(1);
        }

        public void TrySkill2()
        {
            if (_skill2Timer > 0f || Mana < 45f) return;
            if (!BeginAction("skill2", AttackLockTime)) return;
            _skill2Timer = 9f;
            Mana -= 45f;
            PlayAttackAnim("MeleeAttack", _meleeAnimLength);
            OnSkillPerformed?.Invoke(2);
        }

        public void TrySpell()
        {
            if (_spellTimer > 0f || Mana < 60f) return;
            if (!BeginAction("spell", AttackLockTime)) return;
            _spellTimer = 18f;
            Mana -= 60f;
            PlayAttackAnim("RangedAttack", _rangedAnimLength);
            OnSpellCast?.Invoke();
        }

        public void TryItem()
        {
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

            ExitHoverForAttack();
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
            _hoverTimer = 0f;
            PlayClip(IsOnFloor() ? "Idle" : "Jump");
        }

        private void PollMouse()
        {
            var pressed = Input.IsMouseButtonPressed(MouseButton.Left);
            if (pressed && !_charging && _cooldown <= 0f)
            {
                StartCharge();
            }
            else if (!pressed && _charging)
            {
                ReleaseCharge();
            }

            if (Input.IsMouseButtonPressed(MouseButton.Right))
            {
                TryMelee();     // 轮询右键，避免事件被 UI 拦截
            }
        }

        public override void _UnhandledInput(InputEvent @event)
        {
            if (@event is InputEventMouseButton { Pressed: true } mouse && mouse.ButtonIndex == MouseButton.Right)
            {
                TryMelee();
            }
        }

        private void StartCharge()
        {
            _charging = true;
            _chargeTimer = 0f;

            PlayChargeAnim();

            if (_chargeRing == null && _reticle != null)
            {
                _chargeRing = new ChargeRing { Radius = 36f };
                _reticle.GetParent().AddChild(_chargeRing);
            }

            if (_chargeRing != null)
            {
                _chargeRing.Visible = true;
                _chargeRing.Progress = 0f;
            }
        }

        /// <summary>播放蓄力循环动画（翻滚/受击后恢复用）。</summary>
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
            _anims.Play("Charge", ClipBlend);
        }

        private void ReleaseCharge()
        {
            _charging = false;
            var ratio = Mathf.Clamp(_chargeTimer / Mathf.Max(ChargeTime, 0.05f), 0f, 1f);
            var full = _chargeTimer >= ChargeTime;
            _chargeTimer = 0f;

            if (_chargeRing != null)
            {
                _chargeRing.Visible = false;
                _chargeRing.Progress = 0f;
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

            var missile = _missileScene.Instantiate<Node3D>();
            GetParent().AddChild(missile);
            missile.GlobalPosition = origin + dir * 0.8f;

            if (missile is SnowMissile shot)
            {
                shot.Direction = dir;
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
            if (_snowballScene == null) return;

            var weaponId = GameState.Instance?.RangedWeapon ?? "snowball";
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

        /// <summary>近战判定：前方射线，命中受击盒按部位结算（爆头 1.5 倍）。</summary>
        private void DoMeleeHit()
        {
            var aim = GetAimPoint();
            var dir = aim - GlobalPosition;
            dir.Y = 0f;
            if (dir.LengthSquared() < 0.01f)
            {
                dir = -GlobalTransform.Basis.Z;
            }

            dir = dir.Normalized();
            var from = GlobalPosition + new Vector3(0f, 1.0f, 0f);
            var to = from + dir * MeleeRange;

            var query = PhysicsRayQueryParameters3D.Create(from, to);
            query.CollideWithAreas = true;
            var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
            if (hit.Count == 0)
            {
                return;
            }

            if (hit["collider"].As<GodotObject>() is not Hitbox box)
            {
                return;
            }

            var headshot = box.PartName == "head";
            if (box.Owner3D is TrainingDummy dummy)
            {
                dummy.TakeDamage(MeleeDamage * box.DamageMultiplier);
            }

            SpawnMeleeImpact((Vector3)hit["position"], headshot);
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

            var yaw = Mathf.Atan2(flat.X, flat.Z);
            var tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            tween.TweenProperty(this, "rotation:y", yaw, 0.12f);
        }

        /// <summary>光标射线命中受击盒时，返回该部位的世界中心。</summary>
        private Vector3? AimHitboxPoint()
        {
            if (_camera == null)
            {
                return null;
            }

            var mouse = GetViewport().GetMousePosition();
            var from = _camera.ProjectRayOrigin(mouse);
            var to = from + _camera.ProjectRayNormal(mouse) * 100f;
            var query = PhysicsRayQueryParameters3D.Create(from, to);
            query.CollideWithBodies = false;   // 只检测受击盒（Area3D），忽略角色胶囊
            query.CollideWithAreas = true;
            var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);

            if (hit.Count > 0 && hit["collider"].As<GodotObject>() is Hitbox box)
            {
                return HitboxCenter(box);
            }

            return null;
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

        private void CreateMeleeBlade()
        {
            _meleeBlade = new MeshInstance3D
            {
                Name = "MeleeBlade",
                Visible = false,
                Position = new Vector3(0.35f, 1.05f, 0.25f),
                Mesh = new BoxMesh { Size = new Vector3(0.06f, 0.06f, 0.85f) },
            };
            _meleeBlade.MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.82f, 0.94f, 1f),
                EmissionEnabled = true,
                Emission = new Color(0.5f, 0.8f, 1f),
                EmissionEnergyMultiplier = 0.6f,
            };
            AddChild(_meleeBlade);
        }

        private void SwingBlade()
        {
            if (_meleeBlade == null) return;
            _meleeBlade.Visible = true;
            _meleeBlade.Rotation = new Vector3(0f, Mathf.DegToRad(-70f), 0f);
            var tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            tween.TweenProperty(_meleeBlade, "rotation:y", Mathf.DegToRad(70f), 0.22f);
            tween.TweenCallback(Callable.From(() => { if (_meleeBlade != null) _meleeBlade.Visible = false; }));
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

            if (_chargeRing != null)
            {
                _chargeRing.GlobalPosition = GetViewport().GetMousePosition() - _chargeRing.Size / 2f;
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

        /// <summary>光标下方是空瞄(0)/身体(1)/头部(2)。</summary>
        private int ReticleState()
        {
            if (_camera == null)
            {
                return 0;
            }

            var mouse = GetViewport().GetMousePosition();
            var from = _camera.ProjectRayOrigin(mouse);
            var to = from + _camera.ProjectRayNormal(mouse) * 100f;
            var query = PhysicsRayQueryParameters3D.Create(from, to);
            query.CollideWithBodies = false;
            query.CollideWithAreas = true;
            var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);

            if (hit.Count > 0 && hit["collider"].As<GodotObject>() is Hitbox box)
            {
                return box.PartName == "head" ? 2 : 1;
            }

            return 0;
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

        private void PlayAttackAnim(string clip, float animLength)
        {
            if (_anims == null || !_anims.HasAnimation(clip)) return;
            _currentClip = clip;
            _anims.SpeedScale = Mathf.Max(animLength / Mathf.Max(AttackLockTime, 0.05f), 0.2f);
            _anims.Play(clip, 0.12f);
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
        public event System.Action OnItemUsed;
    }
}
