using Godot;

namespace CirnoSnowParty.UI
{
    /// <summary>音乐室：红魔馆门前留声机场景，左下角返回主菜单。</summary>
    public partial class MusicRoom : Node3D
    {
        // The previous 249-frame loop was 10.375 s; 498 frames is exactly 2x slower.
        private const float ShakeLoopSeconds = 498f / 24f;

        private BaseButton? _back;
        private AnimationPlayer? _gateAnim;
        private Camera3D? _camera;
        private Transform3D _cameraBase;
        private float _shakeTime;
        private bool _leaving;

        public override void _Ready()
        {
            _back = GetNodeOrNull<BaseButton>("UI/BackButton");
            if (_back != null)
            {
                _back.Pressed += OnBackPressed;
            }

            // The music room gate glTF is imported with GateOpen / GateClose
            // animations.  It starts closed on disk, so play the opening on entry.
            _gateAnim = GetNodeOrNull<AnimationPlayer>("Gate/AnimationPlayer");
            if (_gateAnim == null)
            {
                var gate = GetNodeOrNull<Node>("Gate");
                _gateAnim = gate?.FindChild("AnimationPlayer", true, false) as AnimationPlayer;
            }
            if (_gateAnim != null && _gateAnim.HasAnimation("GateOpen"))
            {
                _gateAnim.Play("GateOpen");
            }

            // The imported music room uses its own Camera3D.  Keep this current
            // transform as the shake origin and loop a small handheld drift.
            _camera = GetNodeOrNull<Camera3D>("Camera3D");
            if (_camera != null)
            {
                _cameraBase = _camera.Transform;
            }
        }

        public override void _Process(double delta)
        {
            if (_camera == null)
            {
                return;
            }

            _shakeTime = (_shakeTime + (float)delta) % ShakeLoopSeconds;
            float a = (Mathf.Pi * 2f) * _shakeTime / ShakeLoopSeconds;

            // Y vertical motion is kept; Z (depth / roll) is removed because it
            // reads as a dizzying dolly/roll.  X horizontal drift, X pitch and
            // Y yaw remain.  Applied in world space so Z stays fixed.
            var worldOffset = new Vector3(
                0.024f * Mathf.Sin(3f * a),
                0.012f * Mathf.Sin(4f * a),
                0.0f);
            var rotation = Basis.FromEuler(new Vector3(
                Mathf.DegToRad(0.20f) * Mathf.Sin(4f * a),
                Mathf.DegToRad(0.14f) * Mathf.Sin(3f * a),
                0.0f));

            _camera.Transform = new Transform3D(
                _cameraBase.Basis * rotation,
                _cameraBase.Origin + worldOffset);
        }

        private async void OnBackPressed()
        {
            if (_leaving)
            {
                return;
            }
            _leaving = true;
            if (_back != null)
            {
                _back.Disabled = true;
            }

            // Close the gate first, then leave.  The animation ends with the gate
            // fully closed, so the menu is not shown while it is still moving.
            if (_gateAnim != null && _gateAnim.HasAnimation("GateClose"))
            {
                _gateAnim.Play("GateClose");
                await ToSignal(_gateAnim, AnimationPlayer.SignalName.AnimationFinished);
            }

            var transition = CirnoSnowParty.Core.SceneTransition.Instance;
            if (transition != null)
            {
                transition.Play("res://scenes/ui/screens/mainMenu.tscn", cameraMove: false);
            }
            else
            {
                GetTree().ChangeSceneToFile("res://scenes/ui/screens/mainMenu.tscn");
            }
        }
    }
}
