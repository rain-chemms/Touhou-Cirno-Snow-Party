using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 剑状制雪机旋转阶段的持续旋风斩圆环：跟随角色，外半径等于旋转攻击判定半径。
    /// 用环形网格 + 独立旋风纹理/shader，持续旋转，不再重复生成逐次劈砍。
    /// </summary>
    public partial class SwordSpinVortexVfx : Node3D
    {
        [Export] public float OuterRadius { get; set; } = 2.2f;
        [Export] public float InnerRadius { get; set; } = 0.55f;
        [Export] public int Segments { get; set; } = 128;

        private ShaderMaterial _material;
        private Tween _fadeTween;
        private bool _stopping;

        public override void _Ready()
        {
            BuildMesh();
            FadeIn();
        }

        public override void _ExitTree()
        {
            if (_fadeTween != null && _fadeTween.IsValid())
            {
                _fadeTween.Kill();
            }
        }

        private void BuildMesh()
        {
            var shader = GD.Load<Shader>("res://gameAsset/shaders/swordSpinVortex.gdshader");
            var texture = GD.Load<Texture2D>("res://gameAsset/textures/vfx/swordSpinVortex/vortexSwirl.png");
            if (shader == null || texture == null)
            {
                QueueFree();
                return;
            }

            var segments = Mathf.Max(Segments, 16);
            var outer = Mathf.Max(OuterRadius, InnerRadius + 0.1f);
            var vertices = new Vector3[(segments + 1) * 2];
            var uvs = new Vector2[vertices.Length];
            var indices = new int[segments * 6];

            for (var i = 0; i <= segments; i++)
            {
                var t = i / (float)segments;
                var angle = Mathf.Pi * 2f * t;
                var dir = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                vertices[i * 2] = dir * InnerRadius;
                vertices[i * 2 + 1] = dir * outer;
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
            _material.SetShaderParameter("swirl_tex", texture);
            _material.SetShaderParameter("opacity", 0f);
            _material.SetShaderParameter("glow", 2.1f);

            var instance = new MeshInstance3D
            {
                Name = "SpinVortex",
                Mesh = mesh,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = _material,
            };
            AddChild(instance);
        }

        private void FadeIn()
        {
            if (_material == null)
            {
                return;
            }

            _fadeTween = CreateTween();
            _fadeTween.TweenProperty(_material, "shader_parameter/opacity", 1f, 0.12f)
                .SetEase(Tween.EaseType.Out);
        }

        /// <summary>旋转结束时淡出并销毁，避免提前中断时圆环残留。</summary>
        public void Stop()
        {
            if (_stopping)
            {
                return;
            }

            _stopping = true;
            if (_fadeTween != null && _fadeTween.IsValid())
            {
                _fadeTween.Kill();
            }

            if (_material == null)
            {
                QueueFree();
                return;
            }

            _fadeTween = CreateTween();
            _fadeTween.TweenProperty(_material, "shader_parameter/opacity", 0f, 0.16f)
                .SetEase(Tween.EaseType.In);
            _fadeTween.TweenCallback(Callable.From(QueueFree));
        }
    }
}
