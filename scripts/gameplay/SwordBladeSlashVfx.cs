using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 剑状制雪机的尖头刃刀光：两端收尖的月牙刀身，
    /// 使用独立的 shader 与贴图，作为旋转与最后突刺的表现。
    /// </summary>
    public partial class SwordBladeSlashVfx : Node3D
    {
        [Export] public float OuterRadius { get; set; } = 2.25f;
        [Export] public float InnerRadius { get; set; } = 0.8f;
        [Export] public float ArcDegrees { get; set; } = 150f;
        [Export] public float ThicknessPower { get; set; } = 0.85f;
        [Export] public int Segments { get; set; } = 64;

        private const float SweepTime = 0.18f;
        private const float HoldTime = 0.10f;
        private const float EraseTime = 0.30f;
        private const float FadeTime = 0.16f;

        private ShaderMaterial _material;

        public override void _Ready()
        {
            BuildMesh();
            Animate();
        }

        private void BuildMesh()
        {
            var shader = GD.Load<Shader>("res://gameAsset/shaders/swordBladeSlash.gdshader");
            var texture = GD.Load<Texture2D>("res://gameAsset/textures/vfx/swordBladeSlash/bladeStreak.png");
            if (shader == null || texture == null)
            {
                QueueFree();
                return;
            }

            var segments = Mathf.Max(Segments, 12);
            var arc = Mathf.DegToRad(ArcDegrees);
            var vertices = new Vector3[(segments + 1) * 2];
            var uvs = new Vector2[vertices.Length];
            var indices = new int[segments * 6];

            for (var i = 0; i <= segments; i++)
            {
                var t = i / (float)segments;
                var angle = -arc * 0.5f + arc * t;
                var dir = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                var taper = Mathf.Pow(Mathf.Max(Mathf.Sin(t * Mathf.Pi), 0f), ThicknessPower);
                var width = (OuterRadius - InnerRadius) * taper;
                var inner = Mathf.Max(OuterRadius - width, 0.02f);

                vertices[i * 2] = dir * inner;
                vertices[i * 2 + 1] = dir * OuterRadius;
                uvs[i * 2] = new Vector2(t, 0f);
                uvs[i * 2 + 1] = new Vector2(t, 1f);
            }

            for (var i = 0; i < segments; i++)
            {
                var v = i * 2;
                indices[i * 6] = v;
                indices[i * 6 + 1] = v + 2;
                indices[i * 6 + 2] = v + 1;
                indices[i * 6 + 3] = v + 1;
                indices[i * 6 + 4] = v + 2;
                indices[i * 6 + 5] = v + 3;
            }

            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = vertices;
            arrays[(int)Mesh.ArrayType.TexUV] = uvs;
            arrays[(int)Mesh.ArrayType.Index] = indices;

            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

            _material = new ShaderMaterial { Shader = shader };
            _material.SetShaderParameter("blade_tex", texture);
            _material.SetShaderParameter("sweep", 0f);
            _material.SetShaderParameter("erode", 0f);
            _material.SetShaderParameter("opacity", 1f);
            _material.SetShaderParameter("glow", 3.0f);

            var instance = new MeshInstance3D
            {
                Name = "Blade",
                Mesh = mesh,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = _material,
            };
            AddChild(instance);
        }

        private async void Animate()
        {
            if (_material == null)
            {
                return;
            }

            var tween = CreateTween().SetParallel(true);
            tween.TweenProperty(_material, "shader_parameter/sweep", 1f, SweepTime)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(_material, "shader_parameter/glow", 1.85f, 0.22f);
            tween.TweenProperty(_material, "shader_parameter/erode", 1f, EraseTime)
                .SetDelay(SweepTime + HoldTime);
            tween.TweenProperty(_material, "shader_parameter/opacity", 0f, FadeTime)
                .SetDelay(SweepTime + HoldTime + EraseTime * 0.68f);

            await ToSignal(GetTree().CreateTimer(0.85f), SceneTreeTimer.SignalName.Timeout);
            QueueFree();
        }
    }
}
