using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>训练室玩家控制：WASD/方向键移动、鼠标左键发射雪球、相机 2.5D 跟随。</summary>
    public partial class PlayerController : Node3D
    {
        [Export] public float MoveSpeed { get; set; } = 5.5f;
        [Export] public float ShootCooldown { get; set; } = 0.28f;
        [Export] public NodePath CameraPath { get; set; } = new NodePath("../Camera3D");

        private AnimationPlayer _anims;
        private Camera3D _camera;
        private PackedScene _snowballScene;
        private float _cooldown;
        private Vector3 _cameraOffset;
        private string _currentClip = "";

        public override void _Ready()
        {
            _anims = FindChild("AnimationPlayer", true, false) as AnimationPlayer;
            _camera = GetNodeOrNull<Camera3D>(CameraPath);
            _snowballScene = GD.Load<PackedScene>("res://scenes/gameplay/snowball.tscn");

            if (_camera != null)
            {
                _cameraOffset = _camera.Position - GlobalPosition;
            }

            Play("Idle");
        }

        public override void _PhysicsProcess(double delta)
        {
            var dt = (float)delta;
            _cooldown -= dt;

            var input = Input.GetVector("ui_left", "ui_right", "ui_up", "ui_down");
            var direction = new Vector3(input.X, 0f, input.Y);

            if (direction.LengthSquared() > 0.01f)
            {
                direction = direction.Normalized();
                Position += direction * MoveSpeed * dt;
                Rotation = new Vector3(0f, Mathf.Atan2(direction.X, direction.Z), 0f);
                Play("Run");
            }
            else
            {
                Play("Idle");
            }

            FollowCamera(dt);
        }

        private void FollowCamera(float dt)
        {
            if (_camera == null)
            {
                return;
            }

            var target = GlobalPosition + _cameraOffset;
            _camera.GlobalPosition = _camera.GlobalPosition.Lerp(target, Mathf.Clamp(dt * 6f, 0f, 1f));
            _camera.LookAt(GlobalPosition + new Vector3(0f, 1.1f, 0f), Vector3.Up);
        }

        public override void _UnhandledInput(InputEvent @event)
        {
            if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && _cooldown <= 0f)
            {
                Shoot();
            }
        }

        private void Shoot()
        {
            if (_snowballScene == null)
            {
                return;
            }

            _cooldown = ShootCooldown;
            var ball = _snowballScene.Instantiate<Node3D>();
            GetParent().AddChild(ball);
            ball.GlobalPosition = GlobalPosition + new Vector3(0f, 1.0f, 0f) + -GlobalTransform.Basis.Z * 0.7f;
            ball.Rotation = Rotation;
            Play("RangedAttack");
        }

        private void Play(string clip)
        {
            if (_anims == null || _currentClip == clip || !_anims.HasAnimation(clip))
            {
                return;
            }

            _currentClip = clip;
            _anims.Play(clip);
        }
    }
}
