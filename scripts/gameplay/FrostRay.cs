using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>冰冻射线：蓄能后持续光束，可锁定敌人，蓄满松开进入极光模式。</summary>
    public partial class FrostRay : Node3D
    {
        public enum RayState
        {
            Idle,
            Startup,
            Firing,
            UltimateAim,
            Ultimate,
            Cooldown,
        }

        [Export] public float StartupTime { get; set; } = 0.45f;      // 按下到开始发射
        [Export] public float ChargeRate { get; set; } = 0.42f;        // 每秒蓄力
        [Export] public float ChargeDecay { get; set; } = 0.16f;       // 未攻击时每秒衰减
        [Export] public float UltraDrainRate { get; set; } = 0.22f;    // 极光后衰减（闪烁）
        [Export] public float UltimateAimTime { get; set; } = 1.7f;    // 蓄满松手后的锁定前摇
        [Export] public float UltimateDuration { get; set; } = 3.0f;   // 极光持续时间
        [Export] public float MaxRange { get; set; } = 32f;
        [Export] public float AimTurnSpeed { get; set; } = 2.4f;
        [Export] public float FiringTurnSpeed { get; set; } = 0.8f;   // 发射时浮游炮跟随鼠标的转速（弧度/秒）       // 弧度/秒，瞄准跟随
        [Export] public float LockTurnSpeed { get; set; } = 6.0f;      // 锁定目标时转得更快
        [Export] public float DamagePerSecond { get; set; } = 26f;
        [Export] public float UltimateDamagePerSecond { get; set; } = 90f;
        [Export] public float BeamWidthBase { get; set; } = 0.35f;
        [Export] public float BeamWidthRate { get; set; } = 2f;   // 蓄满时宽度 = 基础 × 该倍率
        [Export] public float UltimateWidthScale { get; set; } = 2.5f;

        public float Charge { get; private set; }
        public float BeamWidth => _beamCurrentWidth;

        /// <summary>潜行开火时扫射速度提升。</summary>
        public bool SneakFiring { get; set; }
        public RayState State { get; private set; } = RayState.Idle;
        public bool IsLocked => State is RayState.UltimateAim or RayState.Ultimate;
        /// <summary>当前鼠标瞄准是否已吸附敌人或冰壶。</summary>
        public bool HasLockTarget => IsValidLockTarget(_lockedTarget);
        public bool IsDraining => State == RayState.Cooldown;

        /// <summary>光束正在收束：此时固定浮游炮的位置与朝向，避免光柱甩动。</summary>
        public bool IsBeamRetracting => !BeamActive
            && _beamCurrentWidth > ThinBeamWidth * 1.2f
            && State is RayState.Idle or RayState.Cooldown;

        /// <summary>极光前摇剩余时间（秒），非前摇状态返回 0。</summary>
        public float UltimateAimRemaining => State == RayState.UltimateAim
            ? Mathf.Max(0f, UltimateAimTime - _stateTimer)
            : 0f;
        public bool BeamActive => State is RayState.Firing or RayState.Ultimate;
        public float AimYaw => _yaw;

        /// <summary>浮游炮当前实际瞄准朝向（已按角速度渐变）。</summary>
        public float EmitterAimYaw => _emitterYaw;

        private Node3D _emitterRoot;
        private MeshInstance3D _emitter;
        private MeshInstance3D _emitterRing;
        private Node3D _beamPivot;
        private MeshInstance3D _beamCore;
        private MeshInstance3D _beamShell;
        private Node3D _chargeFocus;
        private MeshInstance3D _muzzleStar;

        private float _yaw;
        private float _stateTimer;
        private float _lockYaw;
        private bool _fireHeld;
        private GodotObject? _lockedTarget;
        private float _lockGraceTimer;
        private Vector3 _lockSmoothPoint;
        private Vector3 _aimPoint;
        private Vector3 _aimPointEye;
        private Node3D _impactRoot;
        private MeshInstance3D _impactBurst;
        private MeshInstance3D _impactRing;
        private MeshInstance3D _impactDecal;
        private float _impactTimer;
        private float _impactLife;
        private float _beamCurrentWidth = 0.006f;

        /// <summary>外壳相对内层圆柱的宽度倍率（1 = 完全同宽）。</summary>
        [Export] public float ShellWidthScale { get; set; } = 1.75f;

        /// <summary>外壳网格原始直径（gltf 中为 0.17m）。</summary>
        private const float ShellMeshWidth = 0.17f;

        /// <summary>内芯网格原始直径（gltf 中为 0.055m）。</summary>
        private const float CoreMeshWidth = 0.055f;

        private const float ThinBeamWidth = 0.006f;   // 蓄力时显示成一条细线
        private const float BeamExpandSpeed = 7f;   // 展开速度（米/秒）
        private const float BeamShrinkSpeed = 2.6f;   // 收回速度（米/秒），比展开慢，保证收束可见
        private float _floatT;
        private Vector3 _ringSpin;
        private bool _emitterPlaced;
        private bool _emitterShown = true;
        private Tween _emitterTween;

        private AudioStreamPlayer3D _beamSfx;
        private AudioStreamPlayer3D _chargeSfx;
        private AudioStreamPlayer3D _masterSparkSfx;
        private AudioStreamPlayer3D _overloadSfx;
        private readonly System.Collections.Generic.List<AudioStreamPlayer3D> _hitSfxPool = new();
        private readonly System.Collections.Generic.Dictionary<PlayerController, float> _playerDamageAccum = new();
        private readonly System.Collections.Generic.Dictionary<PlayerController, float> _ultimatePlayerDamageAccum = new();
        private readonly System.Collections.Generic.Dictionary<AudioStreamPlayer3D, Tween> _sfxFades = new();
        private float _playerDamageFlushTimer;
        private const float PlayerDamageInterval = 0.18f;
        private const float UltimateKnockbackForce = 2f;
        private int _hitSfxIndex;
        private RayState _prevState;
        private StandardMaterial3D _overloadOverlay;
        private float _ringAlign;
        private Vector3 _lastBeamDir = Vector3.Forward;
        private float _emitterYaw;
        private float _emitterPitch;
        private static readonly Vector3 AimPose = new(0.32f, 1.15f, 0.25f);
        private CpuParticles3D _muzzleParticles;
        private CpuParticles3D _beamMotes;
        private CpuParticles3D _impactShards;
        private CpuParticles3D _impactMist;
        private CpuParticles3D _impactMotes;

        public override void _Ready()
        {
            BuildVisuals();
            BuildSfx();
            _yaw = GlobalRotation.Y;
            _emitterYaw = _yaw;
            HideBeam();
        }

        // ---------------------------------------------------------------- 音效

        private void BuildSfx()
        {
            _beamSfx = MakeSfx("BeamSfx", "res://gameAsset/audios/sfx/weapon/frostRay/frostRay_beam.ogg", 4f, loop: true);
            _chargeSfx = MakeSfx("ChargeSfx", "res://gameAsset/audios/sfx/weapon/frostRay/frostRay_energyCharge.ogg", 3f);
            _masterSparkSfx = MakeSfx("MasterSparkSfx", "res://gameAsset/audios/sfx/weapon/frostRay/frostRay_masterSpark.ogg", 6f);
            _overloadSfx = MakeSfx("OverloadSfx", "res://gameAsset/audios/sfx/weapon/frostRay/frostRay_overload.ogg", 4f);

            for (var i = 0; i < 4; i++)
            {
                var player = MakeSfx($"HitSfx{i}", "res://gameAsset/audios/sfx/weapon/frostRay/frostRay_hit.ogg", 5f);
                _hitSfxPool.Add(player);
            }
        }

        private AudioStreamPlayer3D MakeSfx(string name, string path, float volumeDb, bool loop = false)
        {
            var stream = GD.Load<AudioStream>(path);
            if (loop && stream is AudioStreamOggVorbis ogg)
            {
                ogg.Loop = true;
            }

            var player = new AudioStreamPlayer3D
            {
                Name = name,
                Bus = "SFX",
                Stream = stream,
                UnitSize = 8f,
                MaxDistance = 60f,
                VolumeDb = volumeDb,
            };
            AddChild(player);
            return player;
        }

        /// <summary>播放音效同时重置音量并取消残余淡出。</summary>
        private void PlaySfx(AudioStreamPlayer3D player, float baseVolumeDb)
        {
            if (player == null)
            {
                return;
            }

            if (_sfxFades.TryGetValue(player, out var fade))
            {
                fade?.Kill();
                _sfxFades.Remove(player);
            }

            player.VolumeDb = baseVolumeDb;
            player.Play();
        }

        /// <summary>快速降低音量后停止（而不是直接 Stop），用于打断极光/光束音效。</summary>
        private void FadeOutSfx(AudioStreamPlayer3D player, float duration)
        {
            if (player == null || !player.Playing || _sfxFades.ContainsKey(player))
            {
                return;
            }

            var tween = CreateTween();
            tween.TweenProperty(player, "volume_db", -60f, duration)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.In);
            tween.TweenCallback(Callable.From(() =>
            {
                _sfxFades.Remove(player);
                if (IsInstanceValid(player))
                {
                    player.Stop();
                }
            }));
            _sfxFades[player] = tween;
        }

        private void UpdateSfx()
        {
            if (State != _prevState)
            {
                if (State == RayState.Startup)
                {
                    PlaySfx(_chargeSfx, 3f);
                }
                else if (State == RayState.Ultimate)
                {
                    PlaySfx(_masterSparkSfx, 6f);
                }
                else if (State == RayState.Cooldown)
                {
                    PlaySfx(_overloadSfx, 4f);   // 每次过载只播一次
                }

                if (_prevState == RayState.Firing && State != RayState.Firing)
                {
                    FadeOutSfx(_beamSfx, 0.12f);
                }

                _prevState = State;
            }

            if (State == RayState.Firing)
            {
                if (_beamSfx != null && !_beamSfx.Playing)
                {
                    PlaySfx(_beamSfx, 4f);
                }
            }
            else
            {
                FadeOutSfx(_beamSfx, 0.15f);
            }
        }

        private void PlayHitSfx(Vector3 position)
        {
            if (_hitSfxPool.Count == 0)
            {
                return;
            }

            var player = _hitSfxPool[_hitSfxIndex];
            _hitSfxIndex = (_hitSfxIndex + 1) % _hitSfxPool.Count;

            player.GlobalPosition = position;
            player.PitchScale = (float)GD.RandRange(0.95, 1.06);
            player.Play();
        }

        // ---------------------------------------------------------------- 构建外观

        private void BuildVisuals()
        {
            var kitScene = GD.Load<PackedScene>("res://gameAsset/models/bullet/frostRay/weaponModel/frostRayKit.gltf");
            var kit = kitScene.Instantiate<Node3D>();
            kit.Name = "Kit";
            AddChild(kit);

            _emitter = kit.GetNodeOrNull<MeshInstance3D>("frostEmitter");
            _emitterRing = kit.GetNodeOrNull<MeshInstance3D>("frostEmitterRing");
            _beamCore = kit.GetNodeOrNull<MeshInstance3D>("frostBeamCore");
            _beamShell = kit.GetNodeOrNull<MeshInstance3D>("frostBeamShell");
            var focusMesh = kit.GetNodeOrNull<MeshInstance3D>("frostChargeFocus");
            _muzzleStar = kit.GetNodeOrNull<MeshInstance3D>("frostMuzzleStar");

            // 默认把整套 kit 作为本地坐标，枪口在 -Z 0.36
            // 独立于角色朝向：位置与朝向全部用世界坐标计算
            _emitterRoot = new Node3D { Name = "EmitterRoot", TopLevel = true, Position = Vector3.Zero };
            AddChild(_emitterRoot);

            if (_emitter != null)
            {
                _emitter.Reparent(_emitterRoot, false);
                _emitter.Position = Vector3.Zero;
            }

            if (_emitterRing != null)
            {
                _emitterRing.Reparent(_emitterRoot, false);
                _emitterRing.Position = Vector3.Zero;
            }

            // 未用到的冲击特效隐藏，避免出现在角色身上
            // 冲击特效单独放到世界坐标节点，便于在命中点播放
            _impactRoot = new Node3D { Name = "ImpactRoot", TopLevel = true, Visible = false };
            AddChild(_impactRoot);

            foreach (var name in new[] { "frostImpactBurst", "frostImpactRing", "frostDecal" })
            {
                var node = kit.GetNodeOrNull<MeshInstance3D>(name);
                if (node == null)
                {
                    continue;
                }

                node.Reparent(_impactRoot, false);
                node.Position = Vector3.Zero;
                node.Visible = true;
                node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;

                switch (name)
                {
                    case "frostImpactBurst": _impactBurst = node; break;
                    case "frostImpactRing": _impactRing = node; break;
                    case "frostDecal": _impactDecal = node; break;
                }
            }

            CreateParticles(kit);
            CreateImpactParticles();

            // 过载红光叠加层
            _overloadOverlay = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoColor = new Color(1f, 0.15f, 0.15f, 0f),
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            };

            var focusParent = new Node3D { Name = "ChargeFocus", Position = new Vector3(0f, 0f, -0.42f) };
            _emitterRoot.AddChild(focusParent);
            _chargeFocus = focusParent;

            if (focusMesh != null)
            {
                focusMesh.Reparent(focusParent, false);
                focusMesh.Position = Vector3.Zero;
            }

            if (_muzzleStar != null)
            {
                _muzzleStar.Reparent(focusParent, false);
                _muzzleStar.Position = Vector3.Zero;
            }

            _beamPivot = new Node3D { Name = "BeamPivot", TopLevel = true };
            _emitterRoot.AddChild(_beamPivot);

            if (_beamCore != null)
            {
                _beamCore.Reparent(_beamPivot, false);
                _beamCore.Position = Vector3.Zero;
                _beamCore.MaterialOverride = BuildBeamMaterial("res://gameAsset/models/bullet/frostRay/shaders/frost_beam_core.gdshader");
            }

            if (_beamShell != null)
            {
                _beamShell.Reparent(_beamPivot, false);
                _beamShell.Position = Vector3.Zero;
                _beamShell.MaterialOverride = BuildBeamMaterial("res://gameAsset/models/bullet/frostRay/shaders/frost_beam_shell.gdshader");
            }

            foreach (var mesh in new[] { _emitter, _emitterRing, _beamCore, _beamShell, _muzzleStar })
            {
                if (mesh != null)
                {
                    mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                }
            }

            if (_emitterRing != null)
            {
                _emitterRing.RotationDegrees = new Vector3(90f, 0f, 0f);
            }

            if (_muzzleStar != null)
            {
                _muzzleStar.Visible = false;
            }

            if (focusMesh != null)
            {
                focusMesh.Visible = false;
            }
        }

        /// <summary>枪口爆发与光束尘埃。</summary>
        private void CreateParticles(Node3D kit)
        {
            var sparkle = GD.Load<Texture2D>("res://gameAsset/models/bullet/frostRay/particles/sparkle.png");
            var puff = GD.Load<Texture2D>("res://gameAsset/models/bullet/frostRay/particles/soft_puff.png");

            _muzzleParticles = MakeEmitter(sparkle, 20, 0.35f, 0.10f, new Vector3(0.06f, 0.06f, 0.06f));
            _muzzleParticles.OneShot = true;
            _muzzleParticles.Explosiveness = 1f;
            _muzzleParticles.Emitting = false;
            _muzzleParticles.Position = new Vector3(0f, 0f, -0.4f);
            ApplyFadeAndShrink(_muzzleParticles);
            _emitterRoot.AddChild(_muzzleParticles);

            _beamMotes = MakeEmitter(puff, 18, 0.6f, 0.45f, new Vector3(0.35f, 0.35f, 3f));
            _beamMotes.Emitting = false;
            _beamMotes.Position = new Vector3(0f, 0f, -1.5f);
            ApplyFadeAndShrink(_beamMotes);
            _emitterRoot.AddChild(_beamMotes);
        }

        /// <summary>命中处的冰晶碎片、雪雾与持续光点。</summary>
        private void CreateImpactParticles()
        {
            if (_impactRoot == null)
            {
                return;
            }

            // 用单朵雪花贴图，避免 atlas 整张显示成方块
            var snow = GD.Load<Texture2D>("res://gameAsset/textures/vfx/particles/snowFlakeSoft.png");
            var puff = GD.Load<Texture2D>("res://gameAsset/models/bullet/frostRay/particles/soft_puff.png");
            var sparkle = GD.Load<Texture2D>("res://gameAsset/models/bullet/frostRay/particles/sparkle.png");

            // 冰晶碎片：向外飞散
            _impactShards = MakeEmitter(snow, 18, 0.6f, 0.26f, new Vector3(0.05f, 0.05f, 0.05f));
            _impactShards.OneShot = true;
            _impactShards.Explosiveness = 1f;
            _impactShards.Emitting = false;
            _impactShards.Spread = 75f;
            _impactShards.InitialVelocityMin = 1.6f;
            _impactShards.InitialVelocityMax = 4.2f;
            _impactShards.Gravity = new Vector3(0f, -6f, 0f);
            ApplyFadeAndShrink(_impactShards);
            _impactRoot.AddChild(_impactShards);

            // 雪雾：缓慢扩散
            _impactMist = MakeEmitter(puff, 10, 0.9f, 0.5f, new Vector3(0.08f, 0.08f, 0.08f));
            _impactMist.OneShot = true;
            _impactMist.Explosiveness = 1f;
            _impactMist.Emitting = false;
            _impactMist.Spread = 60f;
            _impactMist.InitialVelocityMin = 0.3f;
            _impactMist.InitialVelocityMax = 1.2f;
            _impactMist.Gravity = new Vector3(0f, -0.6f, 0f);
            ApplyFadeAndShrink(_impactMist);
            _impactRoot.AddChild(_impactMist);

            // 持续光点：命中期间不断冒出
            _impactMotes = MakeEmitter(sparkle, 32, 0.7f, 0.32f, new Vector3(0.12f, 0.12f, 0.12f));
            _impactMotes.Emitting = false;
            _impactMotes.Spread = 80f;
            _impactMotes.InitialVelocityMin = 1.0f;
            _impactMotes.InitialVelocityMax = 3.2f;
            ApplyFadeAndShrink(_impactMotes);
            _impactRoot.AddChild(_impactMotes);
        }

        /// <summary>粒子随生命周期缩小并淡出。</summary>
        private static void ApplyFadeAndShrink(CpuParticles3D particles)
        {
            if (particles == null)
            {
                return;
            }

            var gradient = new Gradient();
            gradient.SetColor(0, Colors.White);
            gradient.SetColor(1, new Color(1f, 1f, 1f, 0f));
            particles.ColorRamp = gradient;

            var curve = new Curve();
            curve.AddPoint(new Vector2(0f, 1f));
            curve.AddPoint(new Vector2(0.65f, 0.6f));
            curve.AddPoint(new Vector2(1f, 0f));
            particles.ScaleAmountCurve = curve;

            // 顶点色参与 albedo，才能让 ColorRamp 的 alpha 生效
            if (particles.Mesh is QuadMesh quad && quad.Material is StandardMaterial3D material)
            {
                material.VertexColorUseAsAlbedo = true;
                material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            }
        }

        private static CpuParticles3D MakeEmitter(Texture2D tex, int amount, float lifetime, float size, Vector3 extents)
        {
            var material = new StandardMaterial3D
            {
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoTexture = tex,
                AlbedoColor = Colors.White,
                EmissionEnabled = true,
                Emission = Colors.White,
                EmissionEnergyMultiplier = 2.6f,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            };

            return new CpuParticles3D
            {
                Amount = amount,
                Lifetime = lifetime,
                LocalCoords = false,
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
                EmissionBoxExtents = extents,
                Direction = new Vector3(0f, 0f, -1f),
                Spread = 35f,
                InitialVelocityMin = 0.4f,
                InitialVelocityMax = 1.6f,
                Gravity = Vector3.Zero,
                ScaleAmountMin = size * 0.6f,
                ScaleAmountMax = size,
                Color = Colors.White,
                Mesh = new QuadMesh { Size = new Vector2(size, size), Material = material },
            };
        }

        private ShaderMaterial BuildBeamMaterial(string path)
        {
            var material = new ShaderMaterial { Shader = GD.Load<Shader>(path) };
            material.SetShaderParameter("noise_tex", GD.Load<Texture2D>("res://gameAsset/models/bullet/frostRay/particles/beam_noise.png"));
            return material;
        }

        // ---------------------------------------------------------------- 输入与状态

        public void PressFire()
        {
            if (State is RayState.Startup or RayState.Firing or RayState.UltimateAim
                or RayState.Ultimate or RayState.Cooldown)
            {
                return;   // 冷却/极光/已在蓄能中都不重复触发
            }

            _fireHeld = true;
            State = RayState.Startup;
            _stateTimer = 0f;
            ShowChargeFocus(true);
            PlayMuzzleStar();

            if (_muzzleParticles != null)
            {
                _muzzleParticles.Restart();
                _muzzleParticles.Emitting = true;
            }
        }

        /// <summary>
        /// 打断当前发射（翻滚、被击飞等动作调用）。
        /// 若处于蓄力后的极光发射过程（UltimateAim/Ultimate），被打断时浮游炮直接进入冷却。
        /// </summary>
        public void CancelFire()
        {
            _fireHeld = false;

            if (State is RayState.UltimateAim or RayState.Ultimate)
            {
                // 极光发射被击飞打断：直接冷却，立即停止后续判定与伤害结算
                State = RayState.Cooldown;
                _stateTimer = 0f;
                _lockedTarget = null;
                _lockGraceTimer = 0f;
                _playerDamageAccum.Clear();
                _ultimatePlayerDamageAccum.Clear();
                // 不立即隐藏，交给 UpdateBeam 播放收束动画
                ShowChargeFocus(false);
                // 极光音效快速淡出后停止，避免直接切断
                FadeOutSfx(_masterSparkSfx, 0.18f);
                FadeOutSfx(_beamSfx, 0.12f);
                FadeOutSfx(_chargeSfx, 0.12f);
                return;
            }

            if (State is RayState.Startup or RayState.Firing)
            {
                // 回到 Idle：下次开火必须重新走 0.45s 蓄能
                State = RayState.Idle;
                _stateTimer = 0f;
                // 不立即隐藏，交给 UpdateBeam 播放收束动画
                ShowChargeFocus(false);
                FadeOutSfx(_beamSfx, 0.12f);
                FadeOutSfx(_chargeSfx, 0.12f);
            }
        }

        public void ReleaseFire()
        {
            _fireHeld = false;

            if (State == RayState.Firing)
            {
                if (Charge >= 0.999f)
                {
                    StartUltimateAim();
                }
                else
                {
                    State = RayState.Idle;
                    // 不立即隐藏，交给 UpdateBeam 播放收束动画
                    ShowChargeFocus(false);
                }
            }
            else if (State == RayState.Startup)
            {
                State = RayState.Idle;
                ShowChargeFocus(false);
            }
        }

        public override void _PhysicsProcess(double delta)
        {
            var dt = (float)delta;

            switch (State)
            {
                case RayState.Idle:
                    Charge = Mathf.Max(0f, Charge - ChargeDecay * dt);
                    break;

                case RayState.Startup:
                    _stateTimer += dt;
                    if (_stateTimer >= StartupTime)
                    {
                        State = RayState.Firing;
                        _stateTimer = 0f;
                    }
                    break;

                case RayState.Firing:
                    if (_fireHeld)
                    {
                        Charge = Mathf.Min(1f, Charge + ChargeRate * dt);
                    }
                    break;

                case RayState.UltimateAim:
                    _stateTimer += dt;
                    _yaw = RotateToward(_yaw, _lockYaw, LockTurnSpeed * 0.5f * dt);
                    if (_stateTimer >= UltimateAimTime)
                    {
                        State = RayState.Ultimate;
                        _stateTimer = 0f;
                    }
                    break;

                case RayState.Ultimate:
                    _stateTimer += dt;
                    if (_stateTimer >= UltimateDuration)
                    {
                        State = RayState.Cooldown;
                        _stateTimer = 0f;
                        // 不立即隐藏，交给 UpdateBeam 播放收束动画
                        ShowChargeFocus(false);
                    }
                    break;

                case RayState.Cooldown:
                    Charge = Mathf.Max(0f, Charge - UltraDrainRate * dt);
                    if (Charge <= 0f)
                    {
                        State = RayState.Idle;
                    }
                    break;
            }

            UpdateRingPose(dt);

            if (_chargeFocus != null && _chargeFocus.Visible)
            {
                _chargeFocus.RotateY(dt * 2.2f);
                _chargeFocus.RotateZ(dt * 0.9f);
            }

            UpdateFloatPose(dt);
            UpdateOverloadFlash(dt);
            UpdateImpactLife(dt);
            UpdateSfx();
            FlushPlayerDamage(dt);
        }

        /// <summary>浮游炮：平时绕角色漂浮，瞄准/开火时回到手边瞄准位。</summary>
        private void UpdateFloatPose(float dt)
        {
            if (_emitterRoot == null)
            {
                return;
            }

            // 收束期间冻结位置与朝向，让光柱原地缩回细线
            if (IsBeamRetracting)
            {
                return;
            }

            var anchor = GetParent() as Node3D;
            var origin = anchor?.GlobalPosition ?? GlobalPosition;

            // 从发射口指向目标，补偿自身高度与炮口偏移
            var muzzle = MuzzleWorld();
            var toTarget = EmitterAimPoint() - muzzle;
            var flatDistance = new Vector2(toTarget.X, toTarget.Z).Length();

            float desiredYaw;
            var desiredPitch = 0f;

            if (State is RayState.UltimateAim or RayState.Ultimate)
            {
                desiredYaw = _lockYaw;
            }
            else if (flatDistance > 0.001f)
            {
                desiredYaw = Mathf.Atan2(toTarget.X, toTarget.Z);
                desiredPitch = Mathf.Atan2(toTarget.Y, flatDistance);
            }
            else
            {
                desiredYaw = _emitterYaw;
            }

            // 炮口按角速度逐渐转向目标；蓄能阶段快速对位，漂浮阶段直接跟随
            var turnSpeed = State == RayState.Startup ? 8.0f
                : BeamActive ? FiringTurnSpeed * (SneakFiring ? 2.5f : 1f)
                : 1.2f;   // 漂浮时也缓慢转向，避免棱晶瞬间甩头

            _emitterYaw = RotateToward(_emitterYaw, desiredYaw, turnSpeed * dt);

            // 俯仰单独限速：锁头/锁身体切换时炮口会明显抬起或压下
            var isLockedNow = IsValidLockTarget(_lockedTarget);
            var pitchSpeed = isLockedNow ? Mathf.Min(turnSpeed * 0.45f, 2.2f) : turnSpeed * 0.7f;
            _emitterPitch = RotateToward(_emitterPitch, desiredPitch, pitchSpeed * dt);

            var aimDir = new Vector3(Mathf.Sin(_emitterYaw), 0f, Mathf.Cos(_emitterYaw));
            var right = new Vector3(aimDir.Z, 0f, -aimDir.X);

            var aiming = BeamActive || State is RayState.Startup or RayState.UltimateAim;
            Vector3 target;

            if (aiming)
            {
                // 手边瞄准位：以瞄准方向为基准，不受角色朝向影响
                // 位于角色与瞄准点的水平连线上，保证光束起点与瞄准线重合
                target = origin + aimDir * 0.90f + Vector3.Up * 1.35f;

                // 使用逐帧渐变的炮口角度（_emitterYaw），不要直接用鼠标角度
                _emitterRoot.GlobalRotation = new Vector3(_emitterPitch, _emitterYaw + Mathf.Pi, 0f);
            }
            else
            {
                _floatT += dt;

                // 绕角色漂移（世界坐标）
                var orbit = _floatT * 0.75f;
                target = origin + new Vector3(
                    Mathf.Sin(orbit) * 1.05f,
                    1.30f + Mathf.Sin(_floatT * 1.8f) * 0.10f,
                    Mathf.Cos(orbit) * 0.70f - 0.35f);
            }

            if (!_emitterPlaced)
            {
                _emitterRoot.GlobalPosition = target;
                _emitterPlaced = true;
            }
            else
            {
                var follow = State == RayState.Startup ? 12f : 5f;
                var k = Mathf.Clamp(dt * follow, 0f, 1f);
                _emitterRoot.GlobalPosition = _emitterRoot.GlobalPosition.Lerp(target, k);
            }

            // 漂浮时也按同一套角度，保持连贯
            if (!aiming)
            {
                _emitterRoot.GlobalRotation = new Vector3(_emitterPitch, _emitterYaw + Mathf.Pi, 0f);
            }
        }

        /// <summary>过载时浮游炮整体闪烁红光。</summary>
        private void UpdateOverloadFlash(float dt)
        {
            if (_overloadOverlay == null)
            {
                return;
            }

            if (!IsDraining)
            {
                if (_emitter != null) _emitter.MaterialOverlay = null;
                if (_emitterRing != null) _emitterRing.MaterialOverlay = null;
                return;
            }

            var pulse = 0.5f + 0.5f * Mathf.Sin((float)Time.GetTicksMsec() * 0.02f);
            _overloadOverlay.AlbedoColor = new Color(1f, 0.15f, 0.15f, 0.25f + 0.5f * pulse);

            if (_emitter != null) _emitter.MaterialOverlay = _overloadOverlay;
            if (_emitterRing != null) _emitterRing.MaterialOverlay = _overloadOverlay;
        }

        /// <summary>星环姿态：自由翻滚与"垂直激光"之间平滑过渡。</summary>
        private void UpdateRingPose(float dt)
        {
            if (_emitterRing == null)
            {
                return;
            }

            _ringSpin += new Vector3(0.55f, 1.25f, 0.85f) * dt;

            // 蓄能阶段就开始转向，不必等激光真正射出
            var aligning = State is RayState.Startup or RayState.Firing
                or RayState.UltimateAim or RayState.Ultimate;

            var aimDir = _lastBeamDir;
            if (_emitterRoot != null)
            {
                var facing = -_emitterRoot.GlobalTransform.Basis.Z;
                facing.Y = 0f;
                if (facing.LengthSquared() > 0.0001f)
                {
                    aimDir = facing.Normalized();
                }
            }

            var parentBasis = (_emitterRing.GetParent() as Node3D)?.GlobalBasis ?? Basis.Identity;

            // 翻滚姿态（本地）
            var spinLocal = Basis.FromEuler(new Vector3(
                Mathf.Pi / 2f + _ringSpin.X,
                _ringSpin.Y,
                _ringSpin.Z)).GetRotationQuaternion();

            // 发射姿态：法线对齐激光方向（本地）
            var fireGlobal = Basis.LookingAt(aimDir, Vector3.Up) * new Basis(Vector3.Right, -Mathf.Pi / 2f);
            var fireLocal = (parentBasis.Inverse() * fireGlobal).GetRotationQuaternion();

            _ringAlign = Mathf.MoveToward(_ringAlign, aligning ? 1f : 0f, dt * 4f);
            var blended = spinLocal.Slerp(fireLocal, _ringAlign);

            _emitterRing.Quaternion = blended;
        }

        /// <summary>当前真正瞄准的点：锁定敌人时取它的受击盒中心。</summary>
        private Vector3 EmitterAimPoint()
        {
            if (IsValidLockTarget(_lockedTarget))
            {
                var center = LockTargetCenter(_lockedTarget);

                // 锁定点做一点平滑，避免目标轻微移动时炮口抖动
                if (_lockSmoothPoint == Vector3.Zero)
                {
                    _lockSmoothPoint = center;
                }
                else
                {
                    // 平滑要慢一些，切换头部/身体时炮口是"转过去"而不是瞬移
                    _lockSmoothPoint = _lockSmoothPoint.Lerp(center,
                        Mathf.Clamp((float)GetPhysicsProcessDeltaTime() * 5f, 0f, 1f));
                }

                return _lockSmoothPoint;
            }

            _lockSmoothPoint = Vector3.Zero;

            return _aimPointEye;
        }

        /// <summary>鼠标视线与"炮口高度水平面"的交点，保证激光穿过准星。</summary>
        private Vector3 ComputeEyeAimPoint(Vector3 fallback)
        {
            var camera = GetViewport().GetCamera3D();
            if (camera == null || _emitterRoot == null)
            {
                return fallback + Vector3.Up * 1.0f;
            }

            var mouse = GetViewport().GetMousePosition();
            var rayOrigin = camera.ProjectRayOrigin(mouse);
            var rayDir = camera.ProjectRayNormal(mouse).Normalized();

            var planeY = MuzzleWorld().Y;

            if (Mathf.Abs(rayDir.Y) < 0.0001f)
            {
                return fallback + Vector3.Up * 1.0f;
            }

            var t = (planeY - rayOrigin.Y) / rayDir.Y;
            if (t <= 0f)
            {
                t = 40f;   // 视线朝上时取远处
            }

            return rayOrigin + rayDir * t;
        }

        /// <summary>发射口世界坐标（模型正前方 -Z 偏移）。</summary>
        private Vector3 MuzzleWorld()
        {
            return _emitterRoot.GlobalTransform * new Vector3(0f, 0f, -0.36f);
        }

        /// <summary>受击盒形状中心（Hitbox 节点本身在角色原点，中心在子 CollisionShape3D 上）。</summary>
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

        /// <summary>角色到鼠标瞄准点的水平朝向。</summary>
        private float AimYawToTarget(Vector3 origin)
        {
            var toAim = EmitterAimPoint() - origin;
            toAim.Y = 0f;
            return toAim.LengthSquared() > 0.0001f ? Mathf.Atan2(toAim.X, toAim.Z) : _yaw;
        }

        private void StartUltimateAim()
        {
            State = RayState.UltimateAim;
            _stateTimer = 0f;
            _lockYaw = _yaw;
            // 不立即隐藏，交给 UpdateBeam 收束到细线
            ShowChargeFocus(true);
        }

        // ---------------------------------------------------------------- 瞄准与开火

        /// <summary>每帧更新瞄准：平滑追随鼠标，锁定时追随敌人。</summary>
        public void UpdateAim(Vector3 aimPoint, float dt, Vector3 origin)
        {
            var toAim = aimPoint - origin;
            toAim.Y = 0f;
            if (toAim.LengthSquared() < 0.0001f)
            {
                return;
            }

            _aimPoint = aimPoint;
            _aimPointEye = ComputeEyeAimPoint(aimPoint);
            var desired = Mathf.Atan2(toAim.X, toAim.Z);
            var target = FindLockTarget(aimPoint);

            if (target != null && IsValidLockTarget(target))
            {
                // 直接命中新的受击盒/冰壶：立即切换并刷新宽限
                _lockedTarget = target;
                _lockGraceTimer = 0f;
            }
            else if (IsValidLockTarget(_lockedTarget))
            {
                // 鼠标轻微滑开时保持锁定一小段时间，避免抖动掉锁
                _lockGraceTimer += dt;
                if (_lockGraceTimer > 0.25f)
                {
                    _lockedTarget = null;
                }
            }
            else
            {
                _lockedTarget = null;
                _lockGraceTimer = 0f;
            }

            var turnSpeed = AimTurnSpeed;
            if (IsValidLockTarget(_lockedTarget))
            {
                var toTarget = LockTargetCenter(_lockedTarget) - origin;
                toTarget.Y = 0f;
                desired = Mathf.Atan2(toTarget.X, toTarget.Z);
                turnSpeed = LockTurnSpeed;
            }

            if (State is RayState.UltimateAim or RayState.Ultimate)
            {
                return;   // 极光期间方向锁死
            }

            _yaw = RotateToward(_yaw, desired, turnSpeed * dt);
            Rotation = new Vector3(0f, _yaw, 0f);

            // 瞄准方向由 UpdateFloatPose 在开火时应用，平时保持漂浮自转
        }

        private bool IsFrostRayTarget(GodotObject owner)
        {
            if (owner == null || owner == GetParent())
            {
                return false;
            }

            if (owner is TrainingDummy || owner is PlayerController)
            {
                return true;
            }

            // 召唤出的冰壶也可以被鼠标狙击锁定；不再额外给冰壶挂 Hitbox，
            // 避免近战/弹体命中扫描把冰壶误当成角色。
            return owner is UltimateIceCurlStone stone && stone.IsLockTargetable;
        }

        private bool IsValidLockTarget(GodotObject? target)
        {
            if (target == null || !IsInstanceValid(target))
            {
                return false;
            }

            if (target is Hitbox hitbox)
            {
                return IsFrostRayTarget(hitbox.Owner3D);
            }

            if (target is UltimateIceCurlStone stone)
            {
                return IsFrostRayTarget(stone);
            }

            return false;
        }

        private GodotObject? ResolveLockTarget(GodotObject? collider)
        {
            if (collider is Hitbox hitbox && IsFrostRayTarget(hitbox.Owner3D))
            {
                return hitbox;
            }

            if (collider is UltimateIceCurlStone stone && IsFrostRayTarget(stone))
            {
                return stone;
            }

            return null;
        }

        private static Vector3 LockTargetCenter(GodotObject target)
        {
            if (target is Hitbox hitbox)
            {
                return HitboxCenter(hitbox);
            }

            if (target is UltimateIceCurlStone stone)
            {
                return stone.GlobalPosition;
            }

            return target is Node3D node ? node.GlobalPosition : Vector3.Zero;
        }

        /// <summary>用鼠标视线直接打受击盒/冰壶来找锁定目标（比在落点上打竖线可靠）。</summary>
        private GodotObject? FindLockTarget(Vector3 aimPoint)
        {
            var camera = GetViewport().GetCamera3D();
            if (camera != null)
            {
                var mouse = GetViewport().GetMousePosition();
                var from = camera.ProjectRayOrigin(mouse);
                var dir = camera.ProjectRayNormal(mouse);
                var to = from + dir * 120f;

                var rayQuery = PhysicsRayQueryParameters3D.Create(from, to);
                rayQuery.CollideWithAreas = true;
                var rayHit = GetWorld3D().DirectSpaceState.IntersectRay(rayQuery);
                if (rayHit.Count > 0 && ResolveLockTarget(rayHit["collider"].As<GodotObject>()) is { } rayTarget)
                {
                    return rayTarget;   // 鼠标指头就锁头，指身体就锁身体，指冰壶就锁冰壶
                }
            }

            // 辅助瞄准：鼠标没精确压中时，在视线前方做一次球形探测
            var probeCenter = GetViewport().GetCamera3D() != null
                ? GetViewport().GetCamera3D().ProjectRayOrigin(GetViewport().GetMousePosition())
                    + GetViewport().GetCamera3D().ProjectRayNormal(GetViewport().GetMousePosition()).Normalized() * 12f
                : aimPoint + Vector3.Up * 1.2f;

            var assistSphere = new SphereShape3D { Radius = 1.1f };
            var assistQuery = new PhysicsShapeQueryParameters3D
            {
                Shape = assistSphere,
                Transform = new Transform3D(Basis.Identity, probeCenter),
                CollideWithAreas = true,
            };

            foreach (var overlap in GetWorld3D().DirectSpaceState.IntersectShape(assistQuery, 8))
            {
                if (ResolveLockTarget(overlap["collider"].As<GodotObject>()) is { } assistTarget)
                {
                    return assistTarget;
                }
            }

            // 兜底：在鼠标落点附近做球形检测
            var sphere = new SphereShape3D { Radius = 0.9f };
            var shapeQuery = new PhysicsShapeQueryParameters3D
            {
                Shape = sphere,
                Transform = new Transform3D(Basis.Identity, aimPoint + Vector3.Up * 0.9f),
                CollideWithAreas = true,
            };

            var overlaps = GetWorld3D().DirectSpaceState.IntersectShape(shapeQuery, 8);
            foreach (var overlap in overlaps)
            {
                if (ResolveLockTarget(overlap["collider"].As<GodotObject>()) is { } fallbackTarget)
                {
                    return fallbackTarget;
                }
            }

            return null;
        }

        /// <summary>发射/更新光束（由 PlayerController 每帧调用）。</summary>
        public void UpdateBeam(Vector3 origin)
        {
            if (_beamPivot == null || _beamCore == null)
            {
                return;
            }

            var charging = State is RayState.Startup or RayState.UltimateAim;
            var firing = State is RayState.Firing or RayState.Ultimate;
            var dt = (float)GetPhysicsProcessDeltaTime();

            // 目标宽度：开火时按蓄力/极光计算，蓄力阶段是一条细线
            var targetWidth = 0f;
            if (firing)
            {
                targetWidth = BeamWidthBase * Mathf.Lerp(1f, BeamWidthRate, Charge);
                if (State == RayState.Ultimate)
                {
                    targetWidth *= UltimateWidthScale;
                }
            }
            else if (charging)
            {
                targetWidth = ThinBeamWidth;
            }

            // 展开：匀速且很快；收回：指数衰减，先快后慢
            if (targetWidth > _beamCurrentWidth)
            {
                var expandSpeed = State == RayState.Ultimate ? 16f : BeamExpandSpeed;
                _beamCurrentWidth = Mathf.MoveToward(_beamCurrentWidth, targetWidth, expandSpeed * dt);
            }
            else
            {
                var k = 1f - Mathf.Exp(-9f * dt);
                _beamCurrentWidth = Mathf.Lerp(_beamCurrentWidth, targetWidth, k);

                if (Mathf.Abs(_beamCurrentWidth - targetWidth) < 0.002f)
                {
                    _beamCurrentWidth = targetWidth;
                }
            }

            if (_beamCurrentWidth <= ThinBeamWidth * 0.9f && !firing && !charging)
            {
                _beamCurrentWidth = 0f;
                HideBeam();
                return;
            }

            // 透明度：越接近细线越透明
            var opacity = Mathf.Clamp((_beamCurrentWidth - 0.002f) / 0.012f, 0f, 1f);

            ShowBeam(true);
            if (_beamCore != null) _beamCore.Transparency = 1f - opacity;
            if (_beamShell != null) _beamShell.Transparency = 1f - opacity;

            var from = MuzzleWorld();

            // 光束方向完全由浮游炮朝向决定（含俯仰），炮口转到哪才射到哪
            var dir = -_emitterRoot.GlobalTransform.Basis.Z;
            dir = dir.LengthSquared() > 0.0001f ? dir.Normalized() : Vector3.Forward;
            var to = from + dir * MaxRange;

            var distance = MaxRange;

            // 只有真正开火（且光柱已足够粗）才产生伤害判定
            if (firing && _beamCurrentWidth > 0.02f)
            {
                PushCurlingStones(from, dir);
                if (State == RayState.Ultimate)
                {
                    // 极光贯穿：沿光柱扫过所有敌人，光柱不被第一个目标截断
                    var hitSomething = ApplyPiercingDamage(from, dir, dt);

                    // 即使没有命中目标，也在光柱末端维持命中粒子，保证极光的粒子表现
                    if (!hitSomething && _impactTimer <= 0f)
                    {
                        _impactTimer = 0.08f;
                        ShowImpact(from + dir * (MaxRange * 0.6f));
                    }
                }
                else
                {
                    var query = PhysicsRayQueryParameters3D.Create(from, to);
                    query.CollideWithAreas = true;
                    query.Exclude = BuildLaserExclude();

                    var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
                    if (hit.Count > 0)
                    {
                        var hitPoint = (Vector3)hit["position"];
                        distance = from.DistanceTo(hitPoint);

                        _impactTimer -= dt;
                        if (_impactTimer <= 0f)
                        {
                            _impactTimer = 0.08f;
                            ShowImpact(hitPoint);
                            PlayHitSfx(hitPoint);
                        }

                        if (hit["collider"].As<GodotObject>() is Hitbox box && box.Owner3D != GetParent())
                        {
                            var damage = DamagePerSecond * box.DamageMultiplier * dt;
                            if (box.Owner3D is TrainingDummy dummy)
                            {
                                dummy.TakeDamage(damage);
                                (GetParent() as PlayerController)?.AddPowerFromDamage(damage);
                            }
                            else if (box.Owner3D is PlayerController pc && !pc.IsInvulnerable)
                            {
                                AccumulatePlayerDamage(pc, damage, ultimate: false);
                            }
                        }
                    }
                }
            }

            // 内芯网格本身只有 0.055m，要按实际目标宽度反算缩放
            var coreScale = _beamCurrentWidth / CoreMeshWidth;
            if (_beamCore != null)
            {
                _beamCore.Scale = new Vector3(coreScale, coreScale, distance);
            }

            if (_beamShell != null)
            {
                // 外壳网格本身比内芯粗得多（0.17 vs 0.055），要按实际目标宽度反算缩放
                var shellWidth = _beamCurrentWidth * ShellWidthScale;
                var shellScale = shellWidth / ShellMeshWidth;
                _beamShell.Scale = new Vector3(shellScale, shellScale, distance);
            }

            // LookAt 让光束网格的 -Z 指向目标，自动包含俯仰
            _beamPivot.GlobalPosition = from;

            // 目标几乎在正上/正下方时 Up 与视线平行，LookAt 会失败，换一个上方向
            var upRef = Mathf.Abs(dir.Dot(Vector3.Up)) > 0.98f ? Vector3.Forward : Vector3.Up;
            _beamPivot.LookAt(from + dir, upRef);

            _lastBeamDir = dir;
        }

        /// <summary>收起/放出浮游炮（切换近战时调用），带缩放动画。</summary>
        public void SetEmitterVisible(bool visible)
        {
            if (_emitterRoot == null || _emitterShown == visible)
            {
                return;
            }

            _emitterShown = visible;

            if (_emitterTween != null && _emitterTween.IsValid())
            {
                _emitterTween.Kill();
            }

            if (!visible)
            {
                HideBeam();
                ShowChargeFocus(false);

                _emitterRoot.Visible = true;
                _emitterTween = CreateTween().SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Back);
                _emitterTween.TweenProperty(_emitterRoot, "scale", Vector3.One * 0.02f, 0.18f);
                _emitterTween.TweenProperty(_emitterRing, "scale", Vector3.One * 0.02f, 0.01f);
                _emitterTween.TweenCallback(Callable.From(() =>
                {
                    if (_emitterRoot != null)
                    {
                        _emitterRoot.Visible = false;
                    }
                }));
            }
            else
            {
                _emitterRoot.Visible = true;
                _emitterRoot.Scale = Vector3.One * 0.02f;

                if (_emitterRing != null)
                {
                    _emitterRing.Scale = Vector3.One;
                }

                _emitterTween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
                _emitterTween.Parallel().TweenProperty(_emitterRoot, "scale", Vector3.One, 0.28f);
                _emitterTween.TweenCallback(Callable.From(PlayMuzzleStar));
            }
        }

        // ---------------------------------------------------------------- 视觉辅助

        /// <summary>极光贯穿：用盒体沿光柱扫描，命中路径上所有敌人的受击盒。</summary>
        /// <summary>普通激光射线需要忽略的目标：自身，以及翻滚/倒地起身无敌或已死亡的角色。</summary>
        private Godot.Collections.Array<Rid> BuildLaserExclude()
        {
            var exclude = new Godot.Collections.Array<Rid>();
            if (GetParent() is CollisionObject3D body)
            {
                exclude.Add(body.GetRid());
            }

            foreach (var group in new[] { "player", "trainingDummy" })
            {
                foreach (var node in GetTree().GetNodesInGroup(group))
                {
                    if (node is not PlayerController pc || (!pc.IsInvulnerable && !pc.IsDead))
                    {
                        continue;
                    }

                    exclude.Add(pc.GetRid());
                    foreach (var child in pc.GetChildren())
                    {
                        if (child is Hitbox hitbox)
                        {
                            exclude.Add(hitbox.GetRid());
                        }
                    }
                }
            }

            return exclude;
        }

        private void AccumulatePlayerDamage(PlayerController target, float damage, bool ultimate)
        {
            if (target == null || !IsInstanceValid(target) || target.IsDead || target.IsInvulnerable)
            {
                return;
            }

            var accum = ultimate ? _ultimatePlayerDamageAccum : _playerDamageAccum;
            accum.TryGetValue(target, out var current);
            accum[target] = current + damage;
        }

        private void FlushPlayerDamage(float dt)
        {
            _playerDamageFlushTimer -= dt;
            if (_playerDamageFlushTimer > 0f)
            {
                return;
            }

            _playerDamageFlushTimer = PlayerDamageInterval;

            foreach (var pair in _playerDamageAccum)
            {
                var target = pair.Key;
                if (pair.Value <= 0f || target == null || !IsInstanceValid(target) || target.IsDead)
                {
                    continue;
                }

                if (target.IsKnockdownInvulnerable)
                {
                    continue;
                }

                // 普通冰冻射线：触发普通受击动画
                target.TakeDamage(pair.Value, GlobalPosition, 0f, false);
                (GetParent() as PlayerController)?.AddPowerFromDamage(pair.Value);
            }

            _playerDamageAccum.Clear();

            foreach (var pair in _ultimatePlayerDamageAccum)
            {
                var target = pair.Key;
                if (pair.Value <= 0f || target == null || !IsInstanceValid(target) || target.IsDead)
                {
                    continue;
                }

                // 极光（蓄力攻击）：较小的击飞，按 TakeDamage 的击飞叠加规则继续累积；
                // 命中后使目标浮空定身，避免落地保护中断持续伤害/击飞
                if (target.IsKnockdownInvulnerable)
                {
                    continue;
                }

                target.TakeDamage(pair.Value, GlobalPosition, UltimateKnockbackForce, true, 2.6f);
                (GetParent() as PlayerController)?.AddPowerFromDamage(pair.Value);
                if (!target.IsDead)
                {
                    target.ApplyFrostSuspension(0.35f, 0.85f);
                }
            }

            _ultimatePlayerDamageAccum.Clear();
        }

        private bool ApplyPiercingDamage(Vector3 from, Vector3 dir, float dt)
        {
            var length = MaxRange;
            var radius = Mathf.Max(_beamCurrentWidth * 0.5f, 0.2f);

            var shape = new BoxShape3D
            {
                Size = new Vector3(radius * 2f, radius * 2f, length),
            };

            var basis = Basis.LookingAt(dir, Mathf.Abs(dir.Dot(Vector3.Up)) > 0.98f ? Vector3.Forward : Vector3.Up);
            var query = new PhysicsShapeQueryParameters3D
            {
                Shape = shape,
                Transform = new Transform3D(basis, from + dir * (length * 0.5f)),
                CollideWithAreas = true,
            };

            var hits = GetWorld3D().DirectSpaceState.IntersectShape(query, 32);
            _impactTimer -= dt;

            var damaged = new System.Collections.Generic.HashSet<TrainingDummy>();
            var damagedPlayers = new System.Collections.Generic.HashSet<PlayerController>();
            Vector3? firstHitPoint = null;

            foreach (var overlap in hits)
            {
                if (overlap["collider"].As<GodotObject>() is not Hitbox box || box.Owner3D == GetParent())
                {
                    continue;
                }

                if (box.Owner3D is TrainingDummy dummy)
                {
                    if (!damaged.Add(dummy))
                    {
                        continue;   // 同一目标多个受击盒只结算一次
                    }

                    var damage = UltimateDamagePerSecond * box.DamageMultiplier * dt;
                    dummy.TakeDamage(damage);
                    (GetParent() as PlayerController)?.AddPowerFromDamage(damage);
                }
                else if (box.Owner3D is PlayerController pc)
                {
                    // 翻滚 / 倒地起身无敌期间，激光直接从角色身上穿过
                    if (pc.IsInvulnerable || !damagedPlayers.Add(pc))
                    {
                        continue;
                    }

                    // 极光为蓄力攻击：蓄力伤害使用小击飞，与其它击飞来源可叠加
                    AccumulatePlayerDamage(pc, UltimateDamagePerSecond * box.DamageMultiplier * dt, ultimate: true);
                }
                else
                {
                    continue;
                }

                firstHitPoint ??= HitboxCenter(box);
            }

            if (firstHitPoint.HasValue && _impactTimer <= 0f)
            {
                _impactTimer = 0.08f;
                ShowImpact(firstHitPoint.Value);
                PlayHitSfx(firstHitPoint.Value);
            }

            return damaged.Count > 0 || damagedPlayers.Count > 0;
        }

        /// <summary>命中点：晶体爆发 + 环形冲击 + 霜冻贴花。</summary>
        private void ShowImpact(Vector3 position)
        {
            if (_impactRoot == null)
            {
                return;
            }

            var firstHit = _impactLife <= 0f;

            _impactRoot.Visible = true;
            _impactRoot.GlobalPosition = position + position.DirectionTo(GlobalPosition) * 0.02f;
            _impactRoot.LookAt(GlobalPosition, Vector3.Up);
            _impactLife = 0.22f;

            if (_impactMotes != null)
            {
                _impactMotes.Emitting = true;
            }

            // 圆环保持较小的固定尺寸，持续命中时不再反复弹开/隐藏（避免闪烁）
            if (_impactRing != null)
            {
                _impactRing.Scale = Vector3.One * 0.55f;
            }

            if (_impactDecal != null)
            {
                _impactDecal.Scale = Vector3.One * 0.7f;
            }

            if (!firstHit)
            {
                return;   // 只有间隔后的第一击才播放晶体爆发
            }

            if (_impactBurst != null)
            {
                _impactBurst.Scale = Vector3.One * 0.2f;
                var burst = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
                burst.TweenProperty(_impactBurst, "scale", Vector3.One * 0.7f, 0.12f);
            }

            // 冰晶碎片与雪雾（一次性）
            if (_impactShards != null)
            {
                _impactShards.Restart();
                _impactShards.Emitting = true;
            }

            if (_impactMist != null)
            {
                _impactMist.Restart();
                _impactMist.Emitting = true;
            }
        }

        /// <summary>命中特效应在停止命中后自动隐藏。</summary>
        private void UpdateImpactLife(float dt)
        {
            if (_impactLife <= 0f || _impactRoot == null)
            {
                return;
            }

            _impactLife -= dt;

            if (_impactLife <= 0f)
            {
                _impactRoot.Visible = false;

                if (_impactMotes != null)
                {
                    _impactMotes.Emitting = false;
                }
            }
        }

        /// <summary>冰冻射线光束扫到冰壶时持续施加推力；冰壶自身的推力刷新由 ApplyContinuousPush 限频。</summary>
        private void PushCurlingStones(Vector3 from, Vector3 dir)
        {
            foreach (var node in GetTree().GetNodesInGroup("ultimateIceCurlStone"))
            {
                if (node is not UltimateIceCurlStone stone || !IsInstanceValid(stone))
                {
                    continue;
                }

                var delta = stone.GlobalPosition - from;
                var along = delta.Dot(dir);
                if (along < 0f || along > MaxRange)
                {
                    continue;
                }

                var perpendicular = (delta - dir * along).Length();
                if (perpendicular > 1.05f)
                {
                    continue;
                }

                stone.ApplyContinuousPush(dir, 0.55f);
            }
        }

        private void ShowBeam(bool show)
        {
            if (_beamCore != null) _beamCore.Visible = show;
            if (_beamShell != null) _beamShell.Visible = show;
            if (_beamMotes != null) _beamMotes.Emitting = show;
        }

        private void HideBeam()
        {
            ShowBeam(false);
            _beamCurrentWidth = 0f;

            if (_beamCore != null) _beamCore.Transparency = 0f;
            if (_beamShell != null) _beamShell.Transparency = 0f;
        }

        private void ShowChargeFocus(bool show)
        {
            if (_chargeFocus != null)
            {
                _chargeFocus.Visible = show;
            }
        }

        private void PlayMuzzleStar()
        {
            if (_muzzleStar == null)
            {
                return;
            }

            _muzzleStar.Visible = true;
            _muzzleStar.Scale = Vector3.One * 0.45f;

            var tween = CreateTween();
            tween.TweenProperty(_muzzleStar, "scale", Vector3.One * 1.25f, 0.12f);
            tween.TweenProperty(_muzzleStar, "scale", Vector3.Zero, 0.12f);
            tween.TweenCallback(Callable.From(() => { if (_muzzleStar != null) _muzzleStar.Visible = false; }));
        }

        private static float RotateToward(float current, float target, float maxDelta)
        {
            var diff = Mathf.Wrap(target - current, -Mathf.Pi, Mathf.Pi);
            return current + Mathf.Clamp(diff, -maxDelta, maxDelta);
        }
    }
}
