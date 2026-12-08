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

        private TextureRect _reticle;

        public override void _Ready()
        {
            _anims = FindChild("AnimationPlayer", true, false) as AnimationPlayer;
            _camera = GetNodeOrNull<Camera3D>(CameraPath);
            _snowballScene = GD.Load<PackedScene>("res://scenes/gameplay/snowball.tscn");

            if (_camera != null)
            {
                _cameraOffset = _camera.Position - GlobalPosition;
            }

            CreateReticle();
            Play("Idle");
        }

        private void CreateReticle()
        {
            var texture = GD.Load<Texture2D>("res://gameAsset/textures/ui/hud/hud_lockon_reticle.png");
            if (texture == null)
            {
                return;
            }

            var layer = new CanvasLayer { Name = "AimLayer" };
            AddChild(layer);
            _reticle = new TextureRect
            {
                Texture = texture,
                Size = new Vector2(64, 64),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            layer.AddChild(_reticle);
        }

        private void UpdateReticle()
        {
            if (_reticle == null)
            {
                return;
            }

            _reticle.Position = GetViewport().GetMousePosition() - _reticle.Size / 2f;
        }

        public override void _PhysicsProcess(double delta)
        {
            var dt = (float)delta;
            _cooldown -= dt;

            var input = Input.GetVector("ui_left", "ui_right", "ui_up", "ui_down");
            if (input.LengthSquared() < 0.01f)
            {
                // 兜底：直接轮询 WASD，避免动作映射缺失导致无法移动
                var x = (Input.IsKeyPressed(Key.D) ? 1f : 0f) - (Input.IsKeyPressed(Key.A) ? 1f : 0f);
                var y = (Input.IsKeyPressed(Key.S) ? 1f : 0f) - (Input.IsKeyPressed(Key.W) ? 1f : 0f);
                input = new Vector2(x, y);
            }

            var direction = new Vector3(input.X, 0f, input.Y);

            if (direction.LengthSquared() > 0.01f)
            {
                direction = direction.Normalized();
                Position += direction * MoveSpeed * dt;
                var targetYaw = Mathf.Atan2(direction.X, direction.Z);
                var yawDiff = Mathf.Wrap(targetYaw - Rotation.Y, -Mathf.Pi, Mathf.Pi);
                Rotation = new Vector3(0f, Rotation.Y + yawDiff * Mathf.Clamp(dt * 12f, 0f, 1f), 0f);
                Play("Run");
            }
            else
            {
                Play("Idle");
            }

            FollowCamera(dt);
            UpdateReticle();
        }

        /// <summary>角色朝鼠标指向，便于 2.5D 俯视射击。</summary>
        private void AimAtMouse()
        {
            if (_camera == null)
            {
                return;
            }

            var mouse = _camera.ProjectRayOrigin(GetViewport().GetMousePosition());
            var normal = _camera.ProjectRayNormal(GetViewport().GetMousePosition());
            if (Mathf.Abs(normal.Y) < 0.0001f)
            {
                return;
            }

            var t = -mouse.Y / normal.Y;
            var hit = mouse + normal * t;
            var dir = hit - GlobalPosition;
            dir.Y = 0f;
            if (dir.LengthSquared() > 0.01f)
            {
                Rotation = new Vector3(0f, Mathf.Atan2(dir.X, dir.Z), 0f);
            }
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
