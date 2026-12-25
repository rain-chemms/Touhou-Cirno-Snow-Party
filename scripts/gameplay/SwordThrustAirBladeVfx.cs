using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 剑状制雪机最后突刺的扁气刃：使用独立的扁气刃贴图和 shader，
    /// 水平铺在角色刺出方向，内部带屏幕模糊与折射；旋转阶段不使用本特效。
    /// </summary>
    public partial class SwordThrustAirBladeVfx : Node3D
    {
        [Export] public float Length { get; set; } = 5.0f;
        [Export] public float Width { get; set; } = 1.35f;
        [Export] public float StartOffset { get; set; } = 0.15f;
        [Export] public float ForwardTravel { get; set; } = 0.7f;

        private const float SweepTime = 0.16f;
        private const float HoldTime = 0.12f;
        private const float EraseTime = 0.46f;
        private const float EraseAmount = 0.65f;
        private const float FadeTime = 0.38f;
        private const float Lifetime = 1.15f;

        private ShaderMaterial _material;
        private MeshInstance3D _mesh;

        public override void _Ready()
        {
            BuildMesh();
            Animate();
        }

        private void BuildMesh()
        {
            var shader = GD.Load<Shader>("res://gameAsset/shaders/swordThrustAirBlade.gdshader");
            var texture = GD.Load<Texture2D>("res://gameAsset/textures/vfx/swordThrustAir/airBlade.png");
            if (shader == null || texture == null)
            {
                QueueFree();
                return;
            }

            var halfWidth = Width * 0.5f;
            var backZ = StartOffset;
            var frontZ = StartOffset + Length;

            var vertices = new[]
            {
                new Vector3(-halfWidth, 0f, backZ),
                new Vector3(halfWidth, 0f, backZ),
                new Vector3(-halfWidth, 0f, frontZ),
                new Vector3(halfWidth, 0f, frontZ),
            };
            var uvs = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
            };
            var indices = new[] { 0, 2, 1, 1, 2, 3 };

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
            _material.SetShaderParameter("glow", 3.4f);

            _mesh = new MeshInstance3D
            {
                Name = "AirBlade",
                Mesh = mesh,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = _material,
            };
            AddChild(_mesh);
        }

        private async void Animate()
        {
            if (_material == null || _mesh == null)
            {
                return;
            }

            var tween = CreateTween().SetParallel(true);
            tween.TweenProperty(_material, "shader_parameter/sweep", 1f, SweepTime)
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(_material, "shader_parameter/glow", 2.1f, 0.26f)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.InOut);
            // 消散过程中继续向前滑动，让气刃像被刺出后逐渐风化，而不是原地消失。
            tween.TweenProperty(_mesh, "position:z", ForwardTravel, 0.62f)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(Tween.EaseType.Out);
            tween.TweenProperty(_material, "shader_parameter/erode", EraseAmount, EraseTime)
                .SetDelay(SweepTime + HoldTime)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.InOut);
            tween.TweenProperty(_material, "shader_parameter/opacity", 0f, FadeTime)
                .SetDelay(SweepTime + HoldTime + 0.10f)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.InOut);

            await ToSignal(GetTree().CreateTimer(Lifetime), SceneTreeTimer.SignalName.Timeout);
            QueueFree();
        }
    }
}
