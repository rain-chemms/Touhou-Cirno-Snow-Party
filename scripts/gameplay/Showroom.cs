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
        private int _activeIndex;
        private bool _isJumping;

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

        public override void _UnhandledInput(InputEvent @event)
        {
            if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                PlayJump();
            }
        }

        /// <summary>点击舞台：当前角色跳跃；跳跃过程中不重复触发。</summary>
        public void PlayJump()
        {
            if (_isJumping)
            {
                return;
            }

            var active = _characters.Count > 0 ? _characters[^1] : null;
            if (active == null)
            {
                return;
            }

            _isJumping = true;
            PlayClip(active, "Jump");

            var hop = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            hop.TweenProperty(active, "position:y", 0.32f, 0.24f);
            hop.TweenProperty(active, "position:y", 0.0f, 0.28f).SetEase(Tween.EaseType.In);
            hop.TweenCallback(Callable.From(() =>
            {
                _isJumping = false;
                PlayClip(active, "Idle");
            }));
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
