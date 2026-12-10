using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>新月刀光：程序化月牙网格 + 贴图 shader，参考"Night Elf Scythe"式扫击特效。</summary>
    public partial class SwordSlashArc : Node3D
    {
        [Export] public float InnerRadius { get; set; } = 0.75f;
        [Export] public float OuterRadius { get; set; } = 2.25f;   // 略大于剑尖半径（0.75 + 1.38）
        [Export] public float ArcDegrees { get; set; } = 150f;
        [Export] public int Segments { get; set; } = 56;
        [Export] public float Thickness { get; set; } = 0.55f;   // 月牙厚度（占内外半径差的比例）

        private MeshInstance3D _mesh;
        private MeshInstance3D _edgeMesh;
        private ShaderMaterial _edgeMaterial;
        private MeshInstance3D _distortMesh;
        private ShaderMaterial _distortMaterial;
        private ShaderMaterial _material;
        private float _fade = 1f;
        private CpuParticles3D _sparkles;
        private bool _sweeping;
        private Tween _lifeTween;
        private float _sweepT;

        public override void _Process(double delta)
        {
            if (!_sweeping || _sparkles == null || !IsInstanceValid(_sparkles))
            {
                return;
            }

            const float SweepTime = 0.20f;   // 与挥砍同步
            _sweepT = Mathf.Min(_sweepT + (float)delta / SweepTime, 1f);

            var arc = Mathf.DegToRad(ArcDegrees);
            var angle = -arc * 0.5f + arc * _sweepT;
            var radius = Mathf.Lerp(InnerRadius, OuterRadius, 0.85f);

            _sparkles.Position = new Vector3(Mathf.Sin(angle) * radius, 1.0f, Mathf.Cos(angle) * radius);

            if (_sweepT >= 1f)
            {
                _sweeping = false;
                _sparkles.Emitting = false;   // 扫完停止发射，已有粒子自然飘散

                if (IsInstanceValid(_sparkles))
                {
                    var fade = CreateTween();
                    fade.TweenProperty(_sparkles, "transparency", 1f, 0.35f);
                }
            }
        }

        public override void _Ready()
        {
            Build();
            CreateSparkles();
            AnimateSweep();
        }

        private void Build()
        {
            var shader = GD.Load<Shader>("res://gameAsset/shaders/swordSlashArc.gdshader");
            var tex = GD.Load<Texture2D>("res://gameAsset/textures/vfx/swordSlash/slashBlade.png");

            // 外层柔光：两端收尖的整片月牙
            _mesh = BuildBand(shader, tex, 1.0f, 0f, 1f, 1.5f, 0.012f, "SoftArc");
            _material = _mesh.MaterialOverride as ShaderMaterial;

            // 内层亮刃：贴着外缘的细亮线
            _edgeMesh = BuildBand(shader, tex, 0.10f, 0.75f, 1f, 3.2f, 0f, "EdgeArc");
            _edgeMaterial = _edgeMesh.MaterialOverride as ShaderMaterial;

            // 折射层：中部厚度
            _distortMesh = BuildBand(shader, tex, 0.72f, 0f, 1f, 1f, 0f, "DistortArc");
            var distortShader = GD.Load<Shader>("res://gameAsset/shaders/swordSlashDistort.gdshader");
            _distortMaterial = new ShaderMaterial { Shader = distortShader };
            _distortMaterial.SetShaderParameter("strength", 0.028f);
            _distortMaterial.SetShaderParameter("fade", 1f);
            _distortMaterial.SetShaderParameter("erode", 0f);
            _distortMesh.MaterialOverride = _distortMaterial;

        }


        /// <summary>生成月牙网格：两端收成尖点，中间最厚（thicknessRatio 为最大厚度占比）。</summary>
        private MeshInstance3D BuildBand(Shader shader, Texture2D tex, float thicknessRatio,
            float uvFrom, float uvTo, float intensity, float refract, string nodeName)
        {
            var arc = Mathf.DegToRad(ArcDegrees);
            var segments = Mathf.Max(Segments, 8);
            var maxWidth = (OuterRadius - InnerRadius) * Mathf.Clamp(thicknessRatio, 0.02f, 1f);

            var vertices = new Vector3[(segments + 1) * 2];
            var uvs = new Vector2[vertices.Length];
            var indices = new int[segments * 6];

            for (var i = 0; i <= segments; i++)
            {
                var t = i / (float)segments;
                var angle = -arc * 0.5f + arc * t;
                var dir = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));

                // 刃口一端最厚（刀光从刃口产生），尾端收成尖
                var taper = Mathf.Pow(t, 1.1f);
                var width = maxWidth * taper;
                var rOuter = OuterRadius;
                var rInner = Mathf.Max(rOuter - width, InnerRadius * 0.5f);

                vertices[i * 2] = dir * rInner;
                vertices[i * 2 + 1] = dir * rOuter;
                uvs[i * 2] = new Vector2(t, uvFrom);
                uvs[i * 2 + 1] = new Vector2(t, uvTo);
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

            var material = new ShaderMaterial { Shader = shader };
            material.SetShaderParameter("slash_tex", tex);
            material.SetShaderParameter("intensity", intensity);
            material.SetShaderParameter("refract", refract);
            material.SetShaderParameter("fade", 1f);
            material.SetShaderParameter("erode", 0f);

            var instance = new MeshInstance3D
            {
                Name = nodeName,
                Mesh = mesh,
                Position = Vector3.Zero,   // 圆心由父节点决定，网格放在原点
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = material,
            };

            AddChild(instance);
            return instance;
        }

        /// <summary>提前结束：剑已收招时让残留刀光快速消失，避免和回位动作叠在一起。</summary>
        public void FadeOutNow(float duration = 0.12f)
        {
            if (_material == null)
            {
                return;
            }

            // 停掉原来的生命周期 tween，防止它之后又把 fade 写回来
            if (_lifeTween != null && _lifeTween.IsValid())
            {
                _lifeTween.Kill();
            }

            _sweeping = false;
            if (_sparkles != null && IsInstanceValid(_sparkles))
            {
                _sparkles.Emitting = false;
            }

            var tween = CreateTween().SetParallel(true);
            tween.TweenProperty(_material, "shader_parameter/fade", 0f, duration);
            tween.TweenProperty(_edgeMaterial, "shader_parameter/fade", 0f, duration);
            tween.TweenProperty(_distortMaterial, "shader_parameter/fade", 0f, duration);
            tween.Chain().TweenCallback(Callable.From(QueueFree));
        }

        /// <summary>扫过 + 沿方向腐蚀消散 + 粒子。</summary>
        private async void AnimateSweep()
        {
            Scale = Vector3.One * 1f;
            Rotation = Vector3.Zero;
            _material.SetShaderParameter("erode", 0f);
            _material.SetShaderParameter("fade", 1f);
            _material.SetShaderParameter("progress", 0f);
            _edgeMaterial.SetShaderParameter("progress", 0f);
            _distortMaterial.SetShaderParameter("progress", 0f);

            // 起手闪光：亮一档再回落，制造打击感
            _edgeMaterial.SetShaderParameter("intensity", 5.0f);
            _material.SetShaderParameter("intensity", 2.4f);
            var flash = CreateTween().SetParallel(true);
            flash.TweenProperty(_edgeMaterial, "shader_parameter/intensity", 3.2f, 0.18f);
            flash.TweenProperty(_material, "shader_parameter/intensity", 1.5f, 0.18f);
            _material.SetShaderParameter("erode", 0f);
            _material.SetShaderParameter("refract", 0.012f);

            _lifeTween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            var tween = _lifeTween;
            tween.SetParallel(true);
            // 剑光跟着剑刃扫过（与 PlayerController 的 0.20s 横扫同步）
            tween.TweenProperty(_material, "shader_parameter/progress", 1f, 0.20f);
            tween.TweenProperty(_edgeMaterial, "shader_parameter/progress", 1f, 0.20f);
            tween.TweenProperty(_distortMaterial, "shader_parameter/progress", 1f, 0.20f);

            // 扫完之后再腐蚀消散
            tween.TweenProperty(_material, "shader_parameter/erode", 1f, 0.26f).SetDelay(0.22f);
            tween.TweenProperty(_edgeMaterial, "shader_parameter/erode", 1f, 0.26f).SetDelay(0.22f);
            tween.TweenProperty(_distortMaterial, "shader_parameter/erode", 1f, 0.26f).SetDelay(0.22f);
            tween.TweenProperty(_material, "shader_parameter/fade", 0f, 0.16f).SetDelay(0.36f);
            tween.TweenProperty(_edgeMaterial, "shader_parameter/fade", 0f, 0.16f).SetDelay(0.36f);
            tween.TweenProperty(_distortMaterial, "shader_parameter/fade", 0f, 0.16f).SetDelay(0.36f);

            _sweeping = true;
            _sweepT = 0f;
            if (_sparkles != null)
            {
                _sparkles.Transparency = 0f;   // 复位淡出状态
                _sparkles.Restart();
                _sparkles.Emitting = true;
            }
            await ToSignal(GetTree().CreateTimer(0.8f), SceneTreeTimer.SignalName.Timeout);
            QueueFree();
        }

        /// <summary>冰晶粒子：发射点随刀光扫过弧线，逐渐沿途产生。</summary>
        private void CreateSparkles()
        {
            var material = new ShaderMaterial
            {
                Shader = GD.Load<Shader>("res://gameAsset/shaders/slashParticle.gdshader"),
            };
            material.SetShaderParameter("albedo_tex", GD.Load<Texture2D>("res://gameAsset/textures/ui/icons/icon_snowflake_white.png"));
            material.SetShaderParameter("tint", new Color(1f, 1f, 1f, 1f));   // 纯白
            material.SetShaderParameter("glow", 2.2f);

            _sparkles = new CpuParticles3D
            {
                Name = "Sparkles",
                Amount = 72,
                Lifetime = 0.42f,
                LocalCoords = false,
                Emitting = false,
                EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
                EmissionSphereRadius = 0.3f,
                Direction = Vector3.Up,
                Spread = 65f,
                InitialVelocityMin = 0.6f,
                InitialVelocityMax = 2.4f,
                Gravity = new Vector3(0f, -1.2f, 0f),
                ScaleAmountMin = 0.15f,
                ScaleAmountMax = 0.42f,
                AngleMin = -180f,
                AngleMax = 180f,
                AngularVelocityMin = -150f,
                AngularVelocityMax = 150f,
                Color = new Color(0.85f, 0.95f, 1f, 0.95f),
                Mesh = new QuadMesh { Size = new Vector2(0.13f, 0.13f), Material = material },
                Position = new Vector3(0f, 0f, 1.1f),
            };

            var ramp = new Gradient();
            ramp.Colors = new[]
            {
                new Color(1f, 1f, 1f, 0.95f),
                new Color(1f, 1f, 1f, 0.45f),
                new Color(1f, 1f, 1f, 0f),
            };
            ramp.Offsets = new[] { 0f, 0.55f, 1f };
            _sparkles.ColorRamp = ramp;   // 白色 + 逐渐透明

            // 生命周期内逐渐变小
            var shrink = new Curve();
            shrink.AddPoint(new Vector2(0f, 1f));
            shrink.AddPoint(new Vector2(0.45f, 0.65f));
            shrink.AddPoint(new Vector2(1f, 0.08f));
            _sparkles.ScaleAmountCurve = shrink;

            AddChild(_sparkles);
        }
    }
}
