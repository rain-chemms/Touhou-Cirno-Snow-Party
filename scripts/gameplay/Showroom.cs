using Godot;
using System.Collections.Generic;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 角色展示舞台：3D 背景、入场运镜、点击跳跃、角色切换（旧角色沿曲线走到镜头后，不销毁）。
    /// </summary>
    public partial class Showroom : Node3D
    {
        [Export] public Vector3 CenterSpot { get; set; } = new Vector3(0f, 0f, 0f);
        [Export] public Vector3 SideSpot { get; set; } = new Vector3(-2.8f, 0f, -0.4f);
        [Export] public Vector3 EntrySpot { get; set; } = new Vector3(3.4f, 0f, 0.8f);
        [Export] public float MoveDuration { get; set; } = 1.0f;
        [Export] public Vector3 ShrineEntry { get; set; } = new Vector3(0f, 0f, 6.9f);
        [Export] public Vector3 ShrineDoor { get; set; } = new Vector3(0f, 0f, -13.5f);

        private Camera3D _camera;
        private Node3D _center;
        private readonly List<Node3D> _characters = new();
        private readonly System.Collections.Generic.Dictionary<int, Node3D> _roomAvatars = new();
        private bool _roomAvatarsHooked;
        private readonly System.Collections.Generic.Dictionary<Node3D, Tween> _seatMoveTweens = new();
        private int _activeIndex;
        private bool _isJumping;
        private bool _airborne;
        private int _jumpsUsed;
        private float _jumpOffsetY;
        private float _jumpVelocity;
        private const float JumpGravity = 14f;
        private const float JumpImpulse = 3.6f;
        private const float DoubleJumpImpulse = 4.0f;
        private AudioStreamPlayer _sfx;
        private AudioStream _jumpSound;
        private AudioStream _doubleJumpSound;

        private static readonly Color[] Tints =
        {
            new Color(1f, 1f, 1f),
            new Color(1f, 0.86f, 0.92f),
            new Color(0.86f, 0.94f, 1f),
        };

        public override void _Ready()
        {
            _camera = GetNodeOrNull<Camera3D>("Camera3D");
            _center = GetNodeOrNull<Node3D>("SpotCenter");

            _jumpSound = GD.Load<AudioStream>("res://gameAsset/audios/sfx/jump/jump_land.ogg");
            _doubleJumpSound = GD.Load<AudioStream>("res://gameAsset/audios/sfx/jump/jump_double.ogg");
            _sfx = new AudioStreamPlayer { Name = "JumpSfx", Bus = "SFX", VolumeDb = 0f };
            AddChild(_sfx);

            // 房间场景：左右各显示一张 S 型玩家列表（敌方红 / 我方蓝）
            if (CirnoSnowParty.Core.GameState.Instance != null
                && CirnoSnowParty.Core.GameState.Instance.ShowRoomPlayerPanels)
            {
                CirnoSnowParty.Core.GameState.Instance.ShowRoomPlayerPanels = false;
                AddChild(new CirnoSnowParty.UI.RoomPlayerPanels { Name = "RoomPlayerPanels" });

                // 等待界面：让本地角色站在参道上，作为玩家自己的展示位
                if (_characters.Count == 0)
                {
                    var spot = _center != null ? _center.GlobalPosition : Vector3.Zero;
                    SpawnCharacter(0, spot + new Vector3(0f, 0f, 0.4f));
                }

                // 镜头：从航拍位反向落回本房间的玩家选择机位
                PlayWaitingCameraIntro();

                // 等待房间：为每个玩家显示模型，并跟随座位移动
                var network = CirnoSnowParty.Core.NetworkManager.Instance;
                if (network != null && !_roomAvatarsHooked)
                {
                    _roomAvatarsHooked = true;
                    network.RosterChanged += SyncRoomCharacters;
                }

                SyncRoomCharacters();
            }
        }

        /// <summary>进入房间时：航拍下降 → 对准鸟居 → 穿过鸟居 → 落在参道上望向神社。</summary>
        private void PlayWaitingCameraIntro()
        {
            if (_camera == null)
            {
                return;
            }

            var spot = _center != null ? _center.GlobalPosition : Vector3.Zero;

            // 鸟居在 z=7.8，镜头从它前方穿过，最终停在鸟居内侧的参道上
            var aerial = spot + new Vector3(0f, 40f, 20f);
            var approach = spot + new Vector3(0f, 2.8f, 14.2f);
            var finalPosition = spot + new Vector3(0f, 2.3f, 11.155f);

            var startLook = spot + Vector3.Up * 1.2f;
            var lookAt = spot + Vector3.Up * 1.55f;

            _camera.GlobalPosition = aerial;
            _camera.LookAt(startLook, Vector3.Up);

            // 1) 航拍下降到鸟居前，2) 低速穿过鸟居，3) 停在参道上
            var intro = CreateTween();
            intro.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);

            intro.TweenProperty(_camera, "global_position", approach, 1.05f);
            intro.TweenProperty(_camera, "global_position", finalPosition, 0.75f);

            // 视线全程平滑转向神社
            var look = CreateTween();
            look.TweenMethod(Callable.From<Vector3>(v => _camera.LookAt(v, Vector3.Up)),
                    startLook, lookAt, 1.8f)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        }

        /// <summary>等待房间中把每个已加入玩家放到石板两侧：左敌方、右己方。</summary>
        private void SyncRoomCharacters()
        {
            var network = CirnoSnowParty.Core.NetworkManager.Instance;
            if (network == null)
            {
                return;
            }

            var center = _center != null ? _center.GlobalPosition : Vector3.Zero;
            var localId = network.LocalId;
            var alive = new System.Collections.Generic.HashSet<int>();

            foreach (var pair in network.Players)
            {
                var info = pair.Value;
                var side = info.Side == 1 ? 1 : 0;
                var seat = Mathf.Clamp(info.Seat, 0, 7);

                Vector3 target;
                var jitter = SeatJitter(pair.Key, seat);

                if (seat == 7)
                {
                    // 最末位：神社台阶两侧，与神社保持距离
                    var shrine = GetNodeOrNull<Node3D>("Shrine");
                    var shrinePos = shrine != null
                        ? shrine.GlobalPosition
                        : center + new Vector3(0f, 0f, -24f);

                    var stairX = side == 1 ? -5.4f : 5.4f;
                    target = shrinePos + new Vector3(stairX, 0f, 6.4f);
                }
                else if (seat >= 5)
                {
                    // 6、7 号位：石灯后面站两个人
                    var lanternName = side == 1 ? "LanternL" : "LanternR";
                    var lantern = GetNodeOrNull<Node3D>(lanternName);
                    var basePos = lantern != null
                        ? lantern.GlobalPosition
                        : center + new Vector3(side == 1 ? -2.6f : 2.6f, 0f, -6.6f);

                    var index = seat - 5;
                    var sideOffset = index == 0 ? -0.55f : 0.55f;
                    var depth = index == 0 ? -2.0f : -2.7f;
                    target = basePos + new Vector3(sideOffset, 0f, depth);
                }
                else
                {
                    // 1~5 号位：以石灯为终点参照，从鸟居内侧均匀排到灯前
                    // 前排靠近镜头，横向收得更窄，避免被两侧 UI 遮住
                    var baseX = side == 1 ? -1.8f : 1.6f;
                    var frontFactor = seat == 0 ? 0.62f : seat == 1 ? 0.85f : 1f;

                    // 2~4 号位在 x 轴上再向外错开，避免排成一条直线
                    var widen = seat switch
                    {
                        1 => 0.25f,
                        2 => 0.42f,
                        3 => 0.52f,
                        4 => 0.40f,
                        _ => 0f,
                    };

                    var staggerSign = side == 1 ? -1f : 1f;
                    var jitterScale = seat == 0 ? 0.6f : seat <= 3 ? 1.35f : 1f;
                    var x = baseX * frontFactor + staggerSign * widen + jitter.X * jitterScale;
                    var firstZ = 4.4f;
                    var lastZ = -5.0f;
                    var z = Mathf.Lerp(firstZ, lastZ, seat / 4f) + jitter.Y;
                    target = center + new Vector3(x, 0f, z);
                }

                alive.Add(pair.Key);

                // 左（敌方）朝 +X，右（我方）朝 -X；每人再加一点随机偏转
                var baseYaw = side == 1 ? Mathf.Pi / 2f : -Mathf.Pi / 2f;
                var facing = new Vector3(0f, baseYaw + SeatYaw(pair.Key, seat), 0f);

                if (_roomAvatars.TryGetValue(pair.Key, out var model) && IsInstanceValid(model))
                {
                    // 只有真正换了位置的人才跑动；没受影响的模型保持 Idle
                    if (model.Position.DistanceTo(target) > 0.05f)
                    {
                        MoveRoomCharacter(model, target, facing.Y);
                    }
                    else if (Mathf.Abs(Mathf.AngleDifference(model.Rotation.Y, facing.Y)) > 0.02f)
                    {
                        // 位置没变但朝向变了：只转身，不跑步
                        var turnOnly = CreateTween();
                        turnOnly.TweenProperty(model, "rotation:y", facing.Y, 0.25f)
                            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
                    }

                    continue;
                }

                Node3D spawned;

                if (pair.Key == localId && _characters.Count > 0)
                {
                    spawned = _characters[0];
                }
                else
                {
                    spawned = SpawnCharacter(System.Math.Abs(pair.Key) % Tints.Length, target);
                }

                if (spawned == null)
                {
                    continue;
                }

                spawned.Position = target;
                _roomAvatars[pair.Key] = spawned;

                var turn = CreateTween();
                turn.TweenProperty(spawned, "rotation:y", facing.Y, 0.3f)
                    .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
            }

            var stale = new System.Collections.Generic.List<int>();
            foreach (var pair in _roomAvatars)
            {
                if (!alive.Contains(pair.Key))
                {
                    stale.Add(pair.Key);
                }
            }

            foreach (var id in stale)
            {
                if (!_roomAvatars.Remove(id, out var model) || !IsInstanceValid(model))
                {
                    continue;
                }

                // 本地角色保留（场景退出时一起释放），远端离开的模型立即销毁
                if (id == localId)
                {
                    continue;
                }

                _characters.Remove(model);
                model.QueueFree();
            }
        }

        /// <summary>先转向目标方向并慢速起步，再跑到目标点，到位后转身面向对面阵营。</summary>
        private void MoveRoomCharacter(Node3D model, Vector3 target, float facingY)
        {
            if (!IsInsideTree())
            {
                model.Position = target;
                model.Rotation = new Vector3(0f, facingY, 0f);
                return;
            }

            var delta = target - model.GlobalPosition;
            delta.Y = 0f;
            var distance = delta.Length();

            if (distance < 0.05f)
            {
                if (Mathf.Abs(Mathf.AngleDifference(model.Rotation.Y, facingY)) > 0.02f)
                {
                    var onlyTurn = CreateTween();
                    onlyTurn.TweenProperty(model, "rotation:y", facingY, 0.25f)
                        .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
                }

                return;
            }

            // 目标方向：模型正面为 -Z
            // 模型正面为 +Z：朝向目标方向
            var moveYaw = Mathf.Atan2(delta.X, delta.Z);
            var duration = Mathf.Clamp(0.3f + distance * 0.16f, 0.4f, 1.1f);

            if (_seatMoveTweens.TryGetValue(model, out var previous) && previous != null && previous.IsValid())
            {
                previous.Kill();
            }

            PlayClip(model, FindRunClip(model));

            var tween = CreateTween().SetParallel(true)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
            _seatMoveTweens[model] = tween;

            // 先快速转向移动方向，位移用缓入（起步慢）
            tween.TweenProperty(model, "rotation:y", moveYaw, 0.2f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(model, "position", target, duration);

            tween.Chain().TweenCallback(Callable.From(() =>
            {
                if (!IsInstanceValid(model))
                {
                    return;
                }

                _seatMoveTweens.Remove(model);
                PlayClip(model, "Idle");

                // 到位后转向该座位对应的正面朝向
                var turn = CreateTween();
                turn.TweenProperty(model, "rotation:y", facingY, 0.25f)
                    .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
            }));
        }

        /// <summary>按玩家与座位生成稳定的随机偏移，避免站成一列。</summary>
        private static Vector2 SeatJitter(int peerId, int seat)
        {
            unchecked
            {
                var hash = (uint)(peerId * 73856093) ^ (uint)(seat * 19349663);
                var a = ((hash >> 8) & 0xFF) / 255f;
                var b = ((hash >> 16) & 0xFF) / 255f;
                return new Vector2((a - 0.5f) * 0.9f, (b - 0.5f) * 0.5f);
            }
        }

        /// <summary>每个等待位对应的轻微朝向偏转（约 ±12°），位置稳定。</summary>
        private static float SeatYaw(int peerId, int seat)
        {
            unchecked
            {
                var hash = (uint)(peerId * 83492791) ^ (uint)(seat * 2654435761);
                var value = ((hash >> 20) & 0xFF) / 255f;
                return (value - 0.5f) * 0.42f;   // ±0.21 rad ≈ ±12°
            }
        }

        private static string FindRunClip(Node3D character)
        {
            var player = GetPlayer(character);
            if (player == null)
            {
                return "Idle";
            }

            foreach (var name in new[] { "Run", "run", "Walk", "walk", "Move" })
            {
                if (player.HasAnimation(name))
                {
                    return name;
                }
            }

            return "Idle";
        }

        private Node3D SpawnCharacter(int variant, Vector3 at)
        {
            var scene = GD.Load<PackedScene>("res://scenes/characters/cirno.tscn");
            if (scene == null)
            {
                return null;
            }

            var instance = scene.Instantiate<Node3D>();
            instance.Name = "Character" + variant + "_" + _characters.Count;
            instance.Position = at;
            instance.Rotation = Vector3.Zero;
            ApplyTint(instance, Tints[variant % Tints.Length]);
            AddChild(instance);
            _characters.Add(instance);
            PlayClip(instance, "Idle");
            return instance;
        }

        private static void ApplyTint(Node3D root, Color tint)
        {
            foreach (var node in root.FindChildren("*", "MeshInstance3D", true, false))
            {
                if (node is MeshInstance3D mesh && mesh.Mesh != null)
                {
                    for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
                    {
                        if (mesh.GetActiveMaterial(i) is BaseMaterial3D baseMaterial)
                        {
                            var copy = (BaseMaterial3D)baseMaterial.Duplicate();
                            copy.AlbedoColor = new Color(tint.R, tint.G, tint.B, copy.AlbedoColor.A);
                            mesh.SetSurfaceOverrideMaterial(i, copy);
                        }
                    }
                }
            }
        }

        private static AnimationPlayer GetPlayer(Node3D character) =>
            character.FindChild("AnimationPlayer", true, false) as AnimationPlayer;

        private const float BlendTime = 0.28f;

        private static void PlayClip(Node3D character, string clip)
        {
            var player = GetPlayer(character);
            if (player == null || !player.HasAnimation(clip))
            {
                return;
            }

            var from = player.CurrentAnimation;
            if (from == clip && player.IsPlaying())
            {
                return;
            }

            if (from != clip && !string.IsNullOrEmpty(from) && player.HasAnimation(from))
            {
                player.SetBlendTime(from, clip, BlendTime);
            }

            player.Play(clip, BlendTime);
        }

        /// <summary>待机时让角色转身看着摄像机。</summary>
        private void FaceCamera(Node3D character)
        {
            if (_camera == null || character == null)
            {
                return;
            }

            var toCamera = _camera.GlobalPosition - character.GlobalPosition;
            var targetYaw = Mathf.Atan2(toCamera.X, toCamera.Z);
            var turn = CreateTween().SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Sine);
            turn.TweenProperty(character, "rotation:y", targetYaw, 0.45f);
        }

        /// <summary>平滑转向：每帧向目标朝向插值，避免瞬间甩头。</summary>
        private static void SmoothFace(Node3D character, Vector3 direction, float weight = 0.22f)
        {
            if (direction.LengthSquared() < 0.0001f)
            {
                return;
            }

            var targetYaw = Mathf.Atan2(direction.X, direction.Z);
            var currentYaw = character.Rotation.Y;
            var delta = Mathf.Wrap(targetYaw - currentYaw, -Mathf.Pi, Mathf.Pi);
            character.Rotation = new Vector3(0f, currentYaw + delta * weight, 0f);
        }

        /// <summary>让角色朝向某个方向（模型正面为 +Z）。</summary>
        private static void FaceDirection(Node3D character, Vector3 direction)
        {
            if (direction.LengthSquared() < 0.0001f)
            {
                return;
            }

            character.Rotation = new Vector3(0f, Mathf.Atan2(direction.X, direction.Z), 0f);
        }

        /// <summary>入场运镜：从神社整体俯视推到角色正面。</summary>
        public void PlayIntro()
        {
            if (_camera == null)
            {
                return;
            }

            _camera.Position = new Vector3(9.5f, 11.0f, 16.0f);
            _camera.LookAtFromPosition(_camera.Position, new Vector3(0f, 1.2f, -2f));

            var tween = CreateTween().SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Cubic);
            tween.SetParallel(true);
            tween.TweenProperty(_camera, "position", new Vector3(0.9f, 2.35f, 5.0f), 2.1f);
            tween.Chain().TweenCallback(Callable.From(() =>
            {
                if (_camera != null)
                {
                    _camera.LookAtFromPosition(_camera.Position, new Vector3(0f, 1.05f, 0f));
                }
            }));
        }

        /// <summary>在视口坐标处点击是否命中当前角色模型（命中则跳跃）。</summary>
        public bool TryClickJump(Vector2 viewportPoint)
        {
            if (_jumpsUsed >= 2 || _camera == null)
            {
                return false;
            }

            var active = _characters.Count > 0 ? _characters[^1] : null;
            if (active == null)
            {
                return false;
            }

            var origin = _camera.ProjectRayOrigin(viewportPoint);
            var direction = _camera.ProjectRayNormal(viewportPoint);

            // 用"射线到角色中心点的距离"做命中判定，稳定且不依赖碰撞体
            var center = active.GlobalPosition + new Vector3(0f, 0.85f, 0f);
            var toCenter = center - origin;
            var along = toCenter.Dot(direction);
            if (along <= 0f)
            {
                return false;
            }

            var closest = origin + direction * along;
            var dist = closest.DistanceTo(center);
            if (dist > 0.75f)
            {
                return false;
            }

            PlayJump();
            return true;
        }


        /// <summary>点击舞台：地面起跳，空中再次点击触发二段跳。</summary>
        public void PlayJump()
        {
            var active = _characters.Count > 0 ? _characters[^1] : null;
            if (active == null || _jumpsUsed >= 2)
            {
                return;
            }

            if (!_airborne)
            {
                _airborne = true;
                _isJumping = true;
                _jumpsUsed = 1;
                _jumpOffsetY = 0f;
                _jumpVelocity = JumpImpulse;
                PlayClip(active, "Jump");
                PlaySound(_jumpSound);
                return;
            }

            // 二段跳：重置上升速度，稍微加速
            _jumpsUsed = 2;
            _jumpVelocity = DoubleJumpImpulse;
            PlayClip(active, "Jump");
            PlaySound(_doubleJumpSound);
            SpawnJumpBurst(active);
        }

        /// <summary>二段跳脚底的雪花喷气（与训练场一致）。</summary>
        private void SpawnJumpBurst(Node3D character)
        {
            var material = new StandardMaterial3D
            {
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel,
                AlbedoTexture = GD.Load<Texture2D>("res://gameAsset/textures/ui/icons/icon_snowflake_white.png"),
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                EmissionEnabled = true,
                Emission = new Color(0.75f, 0.92f, 1f),
                EmissionEnergyMultiplier = 3.5f,
                AlbedoColor = Colors.White,
            };

            var particles = new CpuParticles3D
            {
                Name = "JumpBurst",
                OneShot = true,
                Explosiveness = 1f,
                Amount = 18,
                Lifetime = 0.5f,
                LocalCoords = false,
                Direction = Vector3.Down,
                Spread = 55f,
                InitialVelocityMin = 1.6f,
                InitialVelocityMax = 3.4f,
                Gravity = new Vector3(0f, -3f, 0f),
                ScaleAmountMin = 0.3f,
                ScaleAmountMax = 0.8f,
                Color = new Color(0.9f, 0.97f, 1f, 0.9f),
                Mesh = new QuadMesh { Size = new Vector2(0.16f, 0.16f), Material = material },
                Position = new Vector3(0f, 0.05f, 0f),
                Emitting = false,
            };

            character.AddChild(particles);
            particles.Restart();
            particles.Emitting = true;

            var cleanup = CreateTween();
            cleanup.TweenInterval(1.2f);
            cleanup.TweenCallback(Callable.From(() =>
            {
                if (IsInstanceValid(particles))
                {
                    particles.QueueFree();
                }
            }));
        }

        private void PlaySound(AudioStream stream)
        {
            if (_sfx == null || stream == null)
            {
                return;
            }

            _sfx.Stream = stream;
            _sfx.PitchScale = (float)GD.RandRange(0.96, 1.04);
            _sfx.Play();
        }

        public override void _Process(double delta)
        {
            if (!_airborne)
            {
                return;
            }

            var dt = (float)delta;
            var active = _characters.Count > 0 ? _characters[^1] : null;
            if (active == null || !IsInstanceValid(active))
            {
                _airborne = false;
                return;
            }

            _jumpVelocity -= JumpGravity * dt;
            _jumpOffsetY += _jumpVelocity * dt;

            if (_jumpOffsetY <= 0f)
            {
                _jumpOffsetY = 0f;
                _jumpVelocity = 0f;
                _airborne = false;
                _isJumping = false;
                _jumpsUsed = 0;
                PlayClip(active, "Idle");
            }

            active.Position = new Vector3(active.Position.X, _jumpOffsetY, active.Position.Z);
        }


        /// <summary>场上是否还有角色（用于菜单放行判断）。</summary>
        public bool HasCharacters() => _characters.Count > 0;

        /// <summary>清空舞台上的所有角色（主菜单高空俯视时不显示角色）。</summary>
        public void ClearStage()
        {
            foreach (var character in _characters)
            {
                if (IsInstanceValid(character))
                {
                    character.QueueFree();
                }
            }

            _characters.Clear();
            _isJumping = false;
        }

        /// <summary>进入角色选择：当前角色从神社里跑出来，跑到石板路中央。</summary>
        public void BeginSelect()
        {
            ClearStage();
            var hero = SpawnCharacter(_activeIndex, ShrineDoor);
            if (hero == null)
            {
                return;
            }

            WalkAlongCurve(hero, _center != null ? _center.Position : CenterSpot, MoveDuration * 1.25f, CurveSide.ControlEntry, 0f, character =>
            {
                PlayClip(character, "Idle");
                FaceCamera(character);
            });
        }


        /// <summary>返回主菜单：当前角色跑回神社门内并清除，保证菜单状态没有角色。</summary>
        public void ReturnToShrine(System.Action onDone = null)
        {
            var hero = _characters.Count > 0 ? _characters[^1] : null;
            if (hero == null)
            {
                onDone?.Invoke();
                return;
            }

            WalkAlongCurve(hero, ShrineDoor, MoveDuration * 1.2f, CurveSide.ControlBehind, 0f, character =>
            {
                if (IsInstanceValid(character))
                {
                    _characters.Remove(character);
                    character.QueueFree();
                }

                onDone?.Invoke();
            });
        }

        /// <summary>切换角色：旧角色跑回神社内后清除，新角色从神社跑出来。</summary>
        public void SwitchCharacter()
        {
            _activeIndex = (_activeIndex + 1) % Tints.Length;

            var outgoing = _characters.Count > 0 ? _characters[^1] : null;
            if (outgoing != null)
            {
                WalkAlongCurve(outgoing, ShrineDoor, MoveDuration, CurveSide.ControlBehind, 0f, character =>
                {
                    if (IsInstanceValid(character))
                    {
                        _characters.Remove(character);
                        character.QueueFree();
                    }
                });
            }

            var next = SpawnCharacter(_activeIndex, ShrineDoor);
            if (next == null)
            {
                return;
            }

            WalkAlongCurve(next, _center != null ? _center.Position : CenterSpot, MoveDuration * 1.15f, CurveSide.ControlEntry, MoveDuration * 0.45f, character =>
            {
                PlayClip(character, "Idle");
                FaceCamera(character);
            });
        }

        private enum CurveSide
        {
            ControlEntry,
            ControlLeft,
            ControlBehind,
        }

        /// <summary>沿二次贝塞尔曲线行走，并让角色始终面朝前进方向。</summary>
        private void WalkAlongCurve(Node3D character, Vector3 target, float duration, CurveSide side, float delay = 0f, System.Action<Node3D> onDone = null)
        {
            if (character == null)
            {
                return;
            }

            var start = character.Position;
            var control = side switch
            {
                CurveSide.ControlLeft => new Vector3(-1.4f, 0f, 2.2f),
                CurveSide.ControlBehind => new Vector3(-3.2f, 0f, 3.0f),
                _ => new Vector3(2.0f, 0f, -1.2f),
            };

            PlayClip(character, "Run");

            var tween = CreateTween().SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Sine);
            if (delay > 0f)
            {
                tween.TweenInterval(delay);
            }

            tween.TweenMethod(Callable.From<float>(t =>
            {
                if (!IsInstanceValid(character))
                {
                    return;
                }

                var previous = character.Position;
                var point = Quadratic(start, control, target, t);
                character.Position = point;
                SmoothFace(character, point - previous);
            }), 0f, 1f, duration);

            if (onDone != null)
            {
                tween.TweenCallback(Callable.From(() => onDone(character)));
            }
        }

        private static Vector3 Quadratic(Vector3 a, Vector3 b, Vector3 c, float t)
        {
            var u = 1f - t;
            return u * u * a + 2f * u * t * b + t * t * c;
        }
    }
}
