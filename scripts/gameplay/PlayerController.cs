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
        private Node3D _swordPivot;
        private Node3D _swordModel;
        private bool _swinging;
        private System.Collections.Generic.List<CpuParticles3D> _rollMistGroup;
        private AudioStreamPlayer3D _jumpSfx;
        private AudioStreamPlayer3D _doubleJumpSfx;
        private AudioStreamPlayer3D _hoverSfx;
        private AudioStreamPlayer3D _throwSfx;
        private AudioStreamPlayer3D _missileThrowSfx;
        private AudioStreamPlayer3D _missileBlastSfx;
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
            CirnoSnowParty.Core.AudioBusSetup.EnsureBuses();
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
            EnsureRunMist();
            EnsureHoverWind();
            CreateJumpSfx();
            CreateFootstepSfx();
            CreateSwordRig();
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
            UpdateHoverWind(dt);
            UpdateFootsteps(dt);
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
                    var targetYaw = Mathf.Atan2(direction.X, direction.Z);   // +Z 正面朝向移动方向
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

            // 跑步脚底小粒子：潜行/蓄力/翻滚/静止时不发射
            if (_runMist != null && IsInstanceValid(_runMist))
            {
                var moving = direction.LengthSquared() > 0.01f;
                var running = IsOnFloor() && moving && !Input.IsActionPressed("sneak") && !_charging && _rollTimer <= 0f;
                _runMist.Emitting = running;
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

                StopRollMist();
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

        /// <summary>悬浮且移动时喷风痕；转向越快，粒子越小、越密，避免单个大粒子的割裂感。</summary>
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
                }

                return;
            }

            _hoverWindActive = true;

            // 转向越快 → 激活越多发射器（3 → 6）
            var activeCount = Mathf.RoundToInt(Mathf.Lerp(3f, _hoverWindGroup.Count, _hoverTurn));

            // 转向越快 → 粒子越小
            var sizeScale = Mathf.Lerp(1f, 0.32f, _hoverTurn);

            for (var i = 0; i < _hoverWindGroup.Count; i++)
            {
                var wind = _hoverWindGroup[i];
                if (!IsInstanceValid(wind))
                {
                    continue;
                }

                wind.GlobalRotation = new Vector3(0f, yaw, 0f);
                wind.Emitting = i < activeCount;
                wind.ScaleAmountMin = 0.5f * sizeScale;
                wind.ScaleAmountMax = 1.6f * sizeScale;
            }
        }

        /// <summary>脚步与移动动画的落脚帧同步：动画播放位置越过设定帧时发声。</summary>
        private void UpdateFootsteps(float dt)
        {
            if (_footstepSounds == null || _footstepSounds.Length == 0 || _footstepPool.Count == 0 || _anims == null)
            {
                return;
            }

            var sneaking = Input.IsActionPressed("sneak");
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

        /// <summary>悬浮风痕发射器：三种长度 × 2 组，共 6 组，转向越快激活越多。</summary>
        private void EnsureHoverWind()
        {
            if (_hoverWindGroup.Count > 0)
            {
                return;
            }

            for (var duplicate = 0; duplicate < 2; duplicate++)
            {
                foreach (var path in HoverWindShapes)
                {
                    var wind = new CpuParticles3D
                    {
                        Name = "HoverWind",
                        Amount = 7,
                        Lifetime = 0.75f,
                        LocalCoords = false,
                        Direction = Vector3.Back,
                        Spread = 6f,
                        InitialVelocityMin = 0.6f,
                        InitialVelocityMax = 1.6f,
                        Gravity = Vector3.Zero,
                        DampingMin = 0.8f,
                        DampingMax = 1.8f,
                        ScaleAmountMin = 0.5f,
                        ScaleAmountMax = 1.6f,
                        Color = new Color(0.9f, 0.97f, 1f, 0.8f),
                        Mesh = LoadMistMesh(path),
                        EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
                        EmissionBoxExtents = new Vector3(0.4f, 0.5f, 0.22f),
                        Position = new Vector3(0f, 0.85f, -0.28f),
                        Emitting = false,
                    };

                    var ramp = new Gradient();
                    ramp.Colors = new[]
                    {
                        new Color(0.92f, 0.98f, 1f, 0.75f),
                        new Color(0.9f, 0.97f, 1f, 0.3f),
                        new Color(0.9f, 0.97f, 1f, 0f),
                    };
                    ramp.Offsets = new[] { 0f, 0.45f, 1f };
                    wind.ColorRamp = ramp;

                    AddChild(wind);
                    _hoverWindGroup.Add(wind);
                }
            }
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
        private static Mesh LoadMistMesh(string path)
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
                    result.SurfaceSetMaterial(0, CreateMistMaterial());
                    return result;
                }
            }

            var fallback = new SphereMesh { Radius = 0.12f, Height = 0.24f, RadialSegments = 10, Rings = 6 };
            fallback.Material = (Material)CreateMistMaterial();
            return fallback;
        }

        /// <summary>雪雾材质：柔软体积 + 边缘渐隐，并按翻滚随机轻微偏色。</summary>
        private static ShaderMaterial CreateMistMaterial()
        {
            var shader = GD.Load<Shader>("res://gameAsset/shaders/snowMistParticle.gdshader");
            var material = new ShaderMaterial { Shader = shader };
            var tint = (float)GD.RandRange(-0.03, 0.03);
            material.SetShaderParameter("core_color", new Color(0.97f + tint, 0.99f, 1f));
            material.SetShaderParameter("edge_color", new Color(0.78f, 0.90f, 1f));
            material.SetShaderParameter("softness", (float)GD.RandRange(1.6, 3.0));
            material.SetShaderParameter("alpha_mul", (float)GD.RandRange(0.75, 0.95));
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
                    PlaySfx(_jumpSfx);
                }
                else if (_jumpsUsed < 2)
                {
                    _jumpsUsed = 2;
                    Velocity = new Vector3(Velocity.X, JumpVelocity * 0.92f, Velocity.Z);
                    PlayClip("Jump");
                    PlaySfx(_doubleJumpSfx);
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
                    StartHoverSfx();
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
                    StopHoverSfx();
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

            PlaySfx(_missileThrowSfx);
            PlaySfx(_missileBlastSfx);   // 尾焰音效只播一次，不循环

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

        /// <summary>近战判定：145° 扇形多点采样，同一目标只结算一次。</summary>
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
            var baseYaw = Mathf.Atan2(dir.X, dir.Z);

            const float HalfArc = 72.5f;
            const int Samples = 9;
            var from = GlobalPosition + new Vector3(0f, 1.0f, 0f);
            var damaged = new System.Collections.Generic.HashSet<TrainingDummy>();
            var hitAny = false;

            for (var i = 0; i < Samples; i++)
            {
                var t = i / (float)(Samples - 1);
                var yaw = baseYaw + Mathf.DegToRad(Mathf.Lerp(-HalfArc, HalfArc, t));
                var sampleDir = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));
                var to = from + sampleDir * MeleeRange;

                var query = PhysicsRayQueryParameters3D.Create(from, to);
                query.CollideWithAreas = true;
                var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
                if (hit.Count == 0)
                {
                    continue;
                }

                if (hit["collider"].As<GodotObject>() is not Hitbox box)
                {
                    continue;
                }

                var headshot = box.PartName == "head";
                if (box.Owner3D is TrainingDummy dummy && damaged.Add(dummy))
                {
                    dummy.TakeDamage(MeleeDamage * box.DamageMultiplier);
                }

                if (!hitAny)
                {
                    hitAny = true;
                    SpawnMeleeImpact((Vector3)hit["position"], headshot);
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

        /// <summary>雪剑模型：挂在一个绕角色旋转的枢轴上，横扫时刀身沿弧线掠过。</summary>
        private void CreateSwordRig()
        {
            _swordPivot = new Node3D
            {
                Name = "SwordPivot",
                Visible = false,
                Position = new Vector3(0.28f, 1.02f, 0.34f),   // 右手位置
            };

            var scene = GD.Load<PackedScene>("res://gameAsset/models/bullet/snowSword/snowSword.gltf");
            if (scene != null)
            {
                _swordModel = scene.Instantiate<Node3D>();
                _swordModel.Name = "SwordModel";
                _swordModel.Position = Vector3.Zero;          // 剑柄就在枢轴上（即右手）
                _swordModel.Rotation = new Vector3(Mathf.DegToRad(-90f), 0f, 0f);   // +Y → -Z（枢轴前向）
                _swordModel.Scale = Vector3.One * 1.1f;
                _swordPivot.AddChild(_swordModel);
            }

            AddChild(_swordPivot);
        }

        /// <summary>雪剑横扫：快速出现 → 沿 145° 弧线挥砍（轨迹刀光）→ 快速消失。</summary>
        private void SwingBlade()
        {
            if (_swordPivot == null)
            {
                return;
            }

            const float HalfArc = 72.5f;
            const float SweepTime = 0.34f;   // 挥剑更慢

            // 朝鼠标指向的方向转身（与射击一致）
            var aim = GetAimPoint();
            var aimDir = aim - GlobalPosition;
            aimDir.Y = 0f;
            if (aimDir.LengthSquared() > 0.0001f)
            {
                FaceTarget(aimDir.Normalized());
            }

            var pivot = _swordPivot;
            pivot.Visible = true;
            pivot.Scale = Vector3.One * 0.05f;
            pivot.Rotation = new Vector3(0f, Mathf.Pi - Mathf.DegToRad(HalfArc), 0f);   // 以正面为圆心

            var tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
            tween.TweenProperty(pivot, "scale", Vector3.One, 0.06f);
            tween.TweenProperty(pivot, "rotation:y", Mathf.Pi + Mathf.DegToRad(HalfArc), SweepTime)
                .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            tween.TweenProperty(pivot, "scale", Vector3.One * 0.01f, 0.07f)
                .SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);
            tween.TweenCallback(Callable.From(() =>
            {
                if (_swordPivot != null)
                {
                    _swordPivot.Visible = false;
                }

                _swinging = false;
            }));

            // 新月刀光
            var slashScene = GD.Load<PackedScene>("res://scenes/vfx/weapon/snowSwordSlash.tscn");
            if (slashScene != null)
            {
                var slash = slashScene.Instantiate<Node3D>();
                AddChild(slash);
                // 刀光圆心必须与剑的旋转枢轴重合，否则半径线与圆弧会错位
                slash.Position = _swordPivot.Position;
                slash.Rotation = Vector3.Zero;   // 水平平砍
            }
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
