using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>近战攻击范围指示：贴地扇形，半径随蓄力增长，只在蓄力时显示。</summary>
    public partial class MeleeRangeIndicator : Node3D
    {
        [Export] public float ArcDegrees { get; set; } = 145f;
        [Export] public float InnerRatio { get; set; } = 0.15f;
        [Export] public int Segments { get; set; } = 40;

        private readonly MeshInstance3D[] _meshes = new MeshInstance3D[3];
        private readonly ShaderMaterial[] _materials = new ShaderMaterial[3];
        private MeshInstance3D _waveMesh;
        private ShaderMaterial _waveMaterial;
        private ShaderMaterial _material;
        private float _radius = 2.2f;

        public override void _Ready()
        {
            Build();
            BuildWaveRange();
            Visible = false;
        }

        private void Build()
        {
            var arc = Mathf.DegToRad(ArcDegrees);
            var seg = Mathf.Max(Segments, 8);

            var vertices = new Vector3[(seg + 1) * 2];
            var uvs = new Vector2[vertices.Length];
            var indices = new int[seg * 6];

            for (var i = 0; i <= seg; i++)
            {
                var t = i / (float)seg;
                var angle = -arc * 0.5f + arc * t;
                var dir = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));

                vertices[i * 2] = dir * InnerRatio;
                vertices[i * 2 + 1] = dir;
                uvs[i * 2] = new Vector2(0f, t);
                uvs[i * 2 + 1] = new Vector2(1f, t);
            }

            for (var i = 0; i < seg; i++)
            {
                var v = i * 2;
                indices[i * 6] = v; indices[i * 6 + 1] = v + 2; indices[i * 6 + 2] = v + 1;
                indices[i * 6 + 3] = v + 1; indices[i * 6 + 4] = v + 2; indices[i * 6 + 5] = v + 3;
            }

            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = vertices;
            arrays[(int)Mesh.ArrayType.TexUV] = uvs;
            arrays[(int)Mesh.ArrayType.Index] = indices;

            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

            var shader = GD.Load<Shader>("res://gameAsset/shaders/meleeRange.gdshader");
            var fades = new[] { 0.45f, 0.7f, 1f };

            for (var i = 0; i < 3; i++)
            {
                _materials[i] = new ShaderMaterial { Shader = shader };
                _materials[i].SetShaderParameter("fade", fades[i]);

                _meshes[i] = new MeshInstance3D
                {
                    Name = $"Range{i}",
                    TopLevel = true,
                    Mesh = mesh,
                    Visible = false,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    MaterialOverride = _materials[i],
                };

                AddChild(_meshes[i]);
            }
        }

        /// <summary>剑气范围（仅在蓄满时显示）：从剑气起点向前延伸的矩形。</summary>
        private void BuildWaveRange()
        {
            var vertices = new[]
            {
                new Vector3(-0.5f, 0f, 0f),
                new Vector3(0.5f, 0f, 0f),
                new Vector3(-0.5f, 0f, 1f),
                new Vector3(0.5f, 0f, 1f),
            };
            // uv.x = 沿飞行方向(0 近 → 1 远)，uv.y = 横向(0 左 → 1 右)
            var uvs = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
            };
            var indices = new[] { 0, 1, 2, 2, 1, 3 };

            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = vertices;
            arrays[(int)Mesh.ArrayType.TexUV] = uvs;
            arrays[(int)Mesh.ArrayType.Index] = indices;

            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

            _waveMaterial = new ShaderMaterial
            {
                Shader = GD.Load<Shader>("res://gameAsset/shaders/meleeRange.gdshader"),
            };
            _waveMaterial.SetShaderParameter("fill_color", new Color(0.72f, 0.9f, 1f));

            _waveMesh = new MeshInstance3D
            {
                Name = "WaveRange",
                TopLevel = true,
                Mesh = mesh,
                Visible = false,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = _waveMaterial,
            };

            AddChild(_waveMesh);
        }

        /// <summary>更新指示范围：沿冲刺方向铺开三段扇形，覆盖"冲刺 + 劈砍"的完整区域。</summary>
        public void UpdateRange(bool show, float radius, float yaw, Vector3 groundPosition, float lungeDistance = 0f)
        {
            Visible = show;
            if (!show)
            {
                return;
            }

            var dir = new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw));

            // lungeDistance = 0 时只画一个扇形（圆心已在冲刺终点）
            var single = lungeDistance <= 0.01f;
            var offsets = single
                ? new[] { 0f, 0f, 0f }
                : new[] { 0f, lungeDistance * 0.5f, lungeDistance };

            for (var i = 0; i < _meshes.Length; i++)
            {
                if (_meshes[i] == null)
                {
                    continue;
                }

                _meshes[i].Visible = single ? i == _meshes.Length - 1 : true;

                var r = Mathf.Max(radius, 0.2f);
                var basis = new Basis(Vector3.Up, yaw).Scaled(new Vector3(r, 1f, r));
                _meshes[i].GlobalTransform = new Transform3D(basis, groundPosition + dir * offsets[i]);
            }
        }

        /// <summary>显示/隐藏剑气范围矩形。</summary>
        public void UpdateWaveRange(bool show, float length, float width, float yaw, Vector3 groundPosition)
        {
            if (_waveMesh == null)
            {
                return;
            }

            _waveMesh.Visible = show;
            if (!show)
            {
                return;
            }

            var basis = new Basis(Vector3.Up, yaw).Scaled(new Vector3(width, 1f, length));
            _waveMesh.GlobalTransform = new Transform3D(basis, groundPosition);
        }

        /// <summary>设置扇形与剑气预显示的颜色（自己的绿色 / 队友的蓝色）。</summary>
        public void SetPreviewColors(Color fill, Color edge)
        {
            foreach (var material in _materials)
            {
                if (material == null)
                {
                    continue;
                }

                material.SetShaderParameter("fill_color", fill);
                material.SetShaderParameter("edge_color", edge);
            }

            if (_waveMaterial != null)
            {
                _waveMaterial.SetShaderParameter("fill_color", fill);
                _waveMaterial.SetShaderParameter("edge_color", edge);
            }
        }

        public void SetVisible(bool visible)
        {
            Visible = visible;
            foreach (var mesh in _meshes)
            {
                if (mesh != null)
                {
                    mesh.Visible = visible;
                }
            }
        }
    }
}
