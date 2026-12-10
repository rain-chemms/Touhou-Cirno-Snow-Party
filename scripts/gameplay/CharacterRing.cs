using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>角色脚下的显示圈：循环旋转 + 呼吸，后续可扩展为攻击范围指示。</summary>
    public partial class CharacterRing : Node3D
    {
        [Export] public float Diameter { get; set; } = 2.4f;   // 圈的外径（米）
        [Export] public Color Tint { get; set; } = new Color(0.55f, 0.86f, 1f, 1f);

        private MeshInstance3D _mesh;
        private MeshInstance3D _ink;
        private ShaderMaterial _material;
        private float _groundY = float.NaN;
        private bool _snapped;
        private float _breathT;

        public override void _Ready()
        {
            _material = new ShaderMaterial
            {
                Shader = GD.Load<Shader>("res://gameAsset/shaders/characterRing.gdshader"),
            };
            _material.SetShaderParameter("tint", Tint);

            var quad = new QuadMesh
            {
                Size = new Vector2(Diameter, Diameter),
                Material = _material,
            };

            _mesh = new MeshInstance3D
            {
                Name = "Ring",
                TopLevel = true,   // 不继承角色朝向，完全由世界坐标驱动，避免随角色旋转/闪动
                Mesh = quad,
                Position = new Vector3(0f, 0.02f, 0f),
                Rotation = new Vector3(-Mathf.Pi / 2f, 0f, 0f),   // 平铺在地面
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = _material,
            };

            AddChild(_mesh);
            CreateInkLayer();
        }

        /// <summary>墨线描边层：稍大一点、深色 alpha 混合，形成手绘轮廓。</summary>
        private void CreateInkLayer()
        {
            var inkShader = GD.Load<Shader>("res://gameAsset/shaders/characterRingInk.gdshader");
            var inkMaterial = new ShaderMaterial { Shader = inkShader };

            var quad = new QuadMesh
            {
                Size = new Vector2(Diameter * 1.02f, Diameter * 1.02f),
                Material = inkMaterial,
            };

            _ink = new MeshInstance3D
            {
                Name = "Ink",
                TopLevel = true,
                Mesh = quad,
                Position = new Vector3(0f, 0.018f, 0f),
                Rotation = new Vector3(-Mathf.Pi / 2f, 0f, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = inkMaterial,
            };

            AddChild(_ink);
        }

        public override void _PhysicsProcess(double delta)
        {
            SnapToGround((float)delta);
        }

        /// <summary>把圈贴到角色脚下最近的平面（地面 / 站立的障碍物顶面），跳跃时留在原处。</summary>
        private void SnapToGround(float delta)
        {
            var anchor = GetParent() as Node3D;
            if (anchor == null || _mesh == null)
            {
                return;
            }

            var from = anchor.GlobalPosition + Vector3.Up * 1.2f;
            var to = anchor.GlobalPosition + Vector3.Down * 6f;

            var query = PhysicsRayQueryParameters3D.Create(from, to);
            query.CollideWithAreas = false;

            // 排除角色自身刚体，避免射线打到自己、圈往身上闪
            if (anchor is CollisionObject3D body)
            {
                query.Exclude = new Godot.Collections.Array<Rid> { body.GetRid() };
            }

            var hit = anchor.GetWorld3D().DirectSpaceState.IntersectRay(query);

            var normal = Vector3.Up;
            if (hit.Count > 0)
            {
                _groundY = ((Vector3)hit["position"]).Y;
                normal = (Vector3)hit["normal"];
            }

            if (float.IsNaN(_groundY))
            {
                return;
            }

            // 把圈"投射"到该平面上：位置贴住命中点，朝向对齐平面法线
            var center = new Vector3(anchor.GlobalPosition.X, _groundY + 0.02f, anchor.GlobalPosition.Z);
            var up = normal.Normalized();
            var forward = Vector3.Forward.Slide(up);
            if (forward.LengthSquared() < 0.001f)
            {
                forward = Vector3.Right.Slide(up);
            }

            var basis = Basis.LookingAt(forward.Normalized(), up) * new Basis(Vector3.Right, -Mathf.Pi / 2f);

            // 第一次定位直接吸附，之后才做平滑，避免从原点滑入
            if (!_snapped)
            {
                _mesh.GlobalTransform = new Transform3D(basis, center);
                _snapped = true;
                return;
            }

            // 快速平滑：高度/位置与朝向都不硬切
            var k = Mathf.Clamp(delta * 14f, 0f, 1f);
            var smoothPos = _mesh.GlobalPosition.Lerp(center, k);
            var targetQuat = new Quaternion(basis);
            var smoothQuat = _mesh.Quaternion.Slerp(targetQuat, k);

            // 呼吸：整体尺寸微微起伏
            _breathT += delta;
            var pulse = 1f + 0.022f * Mathf.Sin(_breathT * 2.1f);
            var pulseScale = new Vector3(pulse, pulse, 1f);

            _mesh.GlobalTransform = new Transform3D(new Basis(smoothQuat).Scaled(pulseScale), smoothPos);

            if (_ink != null)
            {
                _ink.GlobalTransform = new Transform3D(new Basis(smoothQuat).Scaled(pulseScale * 1.001f), smoothPos - Vector3.Up * 0.002f);
            }
        }

        /// <summary>设置显示圈直径（例如把攻击范围反馈到这个圈上）。</summary>
        public void SetDiameter(float diameter)
        {
            Diameter = Mathf.Max(diameter, 0.2f);
            if (_mesh?.Mesh is QuadMesh quad)
            {
                quad.Size = new Vector2(Diameter, Diameter);
            }
        }

        public void SetTint(Color color)
        {
            Tint = color;
            _material?.SetShaderParameter("tint", color);
        }

        public void SetVisible(bool visible)
        {
            if (_mesh != null)
            {
                _mesh.Visible = visible;
            }
        }
    }
}
