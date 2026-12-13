using Godot;

namespace CirnoSnowParty.Core
{
    /// <summary>全局转场：先下雪覆盖屏幕，再淡出到主菜单之后散去。</summary>
    public partial class SceneTransition : CanvasLayer
    {
        public static SceneTransition Instance { get; private set; }

        private ColorRect _veil;
        private CpuParticles2D _snow;
        private bool _busy;
        private ColorRect _cloud;
        private ColorRect _white;
        private ShaderMaterial _cloudMaterial;
        private readonly System.Collections.Generic.List<MeshInstance3D> _cloudPuffs = new();
        private Camera3D _riseCamera;
        private readonly System.Collections.Generic.List<(ColorRect Rect, ShaderMaterial Mat)> _cloudLayers = new();

        public override void _Ready()
        {
            Instance = this;
            Layer = 100;
            ProcessMode = ProcessModeEnum.Always;

            _veil = new ColorRect
            {
                Name = "Veil",
                Color = new Color(0.93f, 0.97f, 1f, 0f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            AddChild(_veil);
            _veil.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);   // 加入树后再铺满屏幕

            _snow = new CpuParticles2D
            {
                Name = "Snow",
                Amount = 320,
                Lifetime = 1.8f,
                Preprocess = 0.9f,
                Emitting = false,
                OneShot = false,
                EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
                EmissionRectExtents = new Vector2(1100f, 40f),
                Direction = new Vector2(0f, 1f),
                Spread = 18f,
                Gravity = new Vector2(0f, 420f),
                InitialVelocityMin = 180f,
                InitialVelocityMax = 420f,
                ScaleAmountMin = 0.35f,
                ScaleAmountMax = 1.15f,
                AngleMin = -180f,
                AngleMax = 180f,
                AngularVelocityMin = -90f,
                AngularVelocityMax = 90f,
                Texture = GD.Load<Texture2D>("res://gameAsset/textures/ui/icons/icon_snowflake_white.png"),
                Color = new Color(0.58f, 0.79f, 1f, 0.6f),   // 浅蓝
                Position = new Vector2(960f, -60f),
            };
            // 生命周期内逐渐变透明
            var ramp = new Gradient();
            ramp.Colors = new[]
            {
                new Color(0.58f, 0.79f, 1f, 0.7f),
                new Color(0.62f, 0.81f, 1f, 0.35f),
                new Color(0.66f, 0.83f, 1f, 0f),
            };
            ramp.Offsets = new[] { 0f, 0.55f, 1f };
            _snow.ColorRamp = ramp;

            AddChild(_snow);

            // 视口尺寸变化时同步雪片发射区域
            GetViewport().SizeChanged += () =>
            {
                var size = GetViewport().GetVisibleRect().Size;
                _snow.Position = new Vector2(size.X * 0.5f, -60f);
                _snow.EmissionRectExtents = new Vector2(size.X * 0.6f, 40f);
            };

            // 三层不同尺度/速度/透明度的云叠加，形成纵深
            // 远 → 近 五层，层次更密
            _cloud = AddCloudLayer("CloudFar", 0.90f, 0.015f, new Vector2(0.10f, 0.05f), 0.45f);
            _cloudMaterial = _cloudLayers[_cloudLayers.Count - 1].Mat;

            AddCloudLayer("CloudFarMid", 1.35f, 0.028f, new Vector2(-0.16f, 0.08f), 0.62f);
            AddCloudLayer("CloudMid", 2.00f, 0.045f, new Vector2(0.24f, -0.12f), 0.75f);
            AddCloudLayer("CloudNearMid", 2.70f, 0.065f, new Vector2(-0.30f, 0.16f), 0.86f);
            AddCloudLayer("CloudNear", 3.60f, 0.090f, new Vector2(0.38f, -0.20f), 0.95f);

            // 纯白遮罩：切换场景那一帧用它保证 100% 不透明，避免看到 3D 背景
            _white = new ColorRect
            {
                Name = "SolidWhite",
                Color = new Color(1f, 1f, 1f, 0f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            AddChild(_white);
            _white.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            _white.Visible = false;

            _veil.Visible = false;
            _snow.Emitting = false;
        }

        /// <summary>角色选择 → 地图选择：镜头抬升到高空，同时全屏云雾覆盖，再切换场景。</summary>
        /// <summary>递归查找当前激活的 3D 相机（含 SubViewport 内的相机）。</summary>
        private Camera3D FindActiveCamera(Node node)
        {
            if (node is Camera3D cam && cam.Current)
            {
                return cam;
            }

            foreach (var child in node.GetChildren())
            {
                var found = FindActiveCamera(child);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        /// <summary>角色选择 → 地图选择：相机升到高空并转为俯视，同时全屏云雾覆盖，再切换场景。</summary>
        /// <summary>新场景加载后，在相机上方再生成一层云并逐渐散开。</summary>
        private void SpawnArrivalClouds()
        {
            var camera = FindActiveCamera(GetTree().Root);
            if (camera == null)
            {
                return;
            }

            _riseCamera = camera;
            SpawnCloudPuffs(camera, 90f);

            // 让新场景里的云在 2.2s 内向上飘走并淡出
            foreach (var puff in _cloudPuffs)
            {
                if (!IsInstanceValid(puff))
                {
                    continue;
                }

                var tween = CreateTween().SetParallel();
                var rise = puff.Position + Vector3.Up * 60f;
                tween.TweenProperty(puff, "position", rise, 2.2f)
                    .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
                tween.TweenProperty(puff, "transparency", 1f, 2.2f)
                    .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
            }
        }

        private void ClearCloudPuffs()
        {
            foreach (var puff in _cloudPuffs)
            {
                if (IsInstanceValid(puff))
                {
                    puff.QueueFree();
                }
            }

            _cloudPuffs.Clear();
        }

        /// <summary>生成穿越用的 3D 云团，分布在相机上升路径周围。</summary>
        private void SpawnCloudPuffs(Camera3D camera, float riseHeight)
        {
            foreach (var puff in _cloudPuffs)
            {
                if (IsInstanceValid(puff))
                {
                    puff.QueueFree();
                }
            }

            _cloudPuffs.Clear();

            var texture = GD.Load<Texture2D>("res://gameAsset/textures/vfx/cloud/cloudPuff.png");
            if (texture == null || camera == null)
            {
                return;
            }

            var scene = GetTree().CurrentScene;
            if (scene == null)
            {
                return;
            }

            var rng = new RandomNumberGenerator { Seed = 20261213 };
            var origin = camera.GlobalPosition;

            for (var i = 0; i < 44; i++)
            {
                var material = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                    AlbedoTexture = texture,
                    AlbedoColor = new Color(0.97f, 0.98f, 1f, rng.RandfRange(0.7f, 1f)),
                    TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
                };

                var puff = new MeshInstance3D
                {
                    Mesh = new QuadMesh { Size = new Vector2(1f, 1f) },
                    MaterialOverride = material,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                };

                var angle = rng.RandfRange(0f, Mathf.Tau);
                var radius = rng.RandfRange(26f, 150f);
                var height = rng.RandfRange(-8f, riseHeight + 60f);
                var size = rng.RandfRange(110f, 260f);

                puff.Position = origin + new Vector3(
                    Mathf.Cos(angle) * radius,
                    height,
                    Mathf.Sin(angle) * radius);
                puff.Scale = new Vector3(size, size * rng.RandfRange(0.55f, 0.85f), 1f);

                scene.AddChild(puff);
                _cloudPuffs.Add(puff);
            }

            _riseCamera = camera;
        }

        /// <summary>角色选择 → 地图选择：缓慢升空、穿过云层，再切换场景。</summary>
        public void PlayWithRise(string scenePath, float riseHeight = 120f, float duration = 1.7f)
        {
            if (_busy)
            {
                return;
            }

            _busy = true;
            foreach (var layer in _cloudLayers)
            {
                layer.Rect.Visible = true;
                layer.Mat.SetShaderParameter("density", 0.0f);
            }

            _white.Visible = true;
            _white.Color = new Color(1f, 1f, 1f, 0f);

            var camera = FindActiveCamera(GetTree().Root);
            SpawnCloudPuffs(camera, riseHeight);

            var rise = CreateTween().SetParallel();
            // 云雾快速压满：升空过程中直接从 0 冲到完全不透明
            rise.TweenMethod(Callable.From<float>(v => _cloudMaterial.SetShaderParameter("density", v)),
                0.0f, 0.85f, duration * 0.7f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);

            if (camera != null)
            {
                var startPos = camera.GlobalPosition;
                var startRot = camera.Rotation;

                rise.TweenProperty(camera, "global_position", startPos + Vector3.Up * riseHeight, duration)
                    .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);

                // 俯角立刻开始转，且比升空更快到位，避免"升完了才转"
                var endRot = new Vector3(Mathf.DegToRad(-72f), startRot.Y, 0f);
                rise.TweenMethod(Callable.From<Vector3>(v => camera.Rotation = v), startRot, endRot, duration * 0.5f)
                    .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            }

            // 白幕在切换前 0.4s 渐入，避免一帧直接变白
            var cover = CreateTween();
            cover.TweenInterval(Mathf.Max(0f, duration - 0.4f));
            cover.TweenProperty(_white, "color:a", 1f, 0.4f)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);

            // 旧界面淡出
            var scene = GetTree().CurrentScene;
            if (scene != null)
            {
                FadeLayers(scene, rise, duration);
            }

            // 升空到顶后云雾压满，切场景
            rise.Chain().TweenCallback(Callable.From(() =>
            {
                foreach (var layer in _cloudLayers)
                {
                    layer.Mat.SetShaderParameter("density", 1.3f);
                }
                GetTree().Paused = false;
                var error = GetTree().ChangeSceneToFile(scenePath);
                if (error != Error.Ok)
                {
                    GD.PushError($"SceneTransition: 无法切换到 {scenePath} ({error})");
                }

                // 新场景里继续穿过一层云，避免切场景瞬间"过场消失"
                CallDeferred(nameof(SpawnArrivalClouds));
            }));

            // 注意：必须每步再次 Chain()，否则并行 tween 会让后面的回调与淡出同时执行，
            // 导致云雾在切换瞬间就被隐藏
            rise.Chain().TweenInterval(0.05f);
            rise.Chain().TweenProperty(_cloudMaterial, "shader_parameter/density", 0.0f, 0.85f)

                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);

            // 白幕与新场景的云同时淡出，露出幻想乡
            var reveal = CreateTween();
            reveal.TweenInterval(0.1f);
            reveal.TweenProperty(_white, "color:a", 0f, 1.1f)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
            rise.Chain().TweenCallback(Callable.From(() =>
            {
                foreach (var layer in _cloudLayers)
                {
                    layer.Rect.Visible = false;
                }

                _white.Visible = false;
                _busy = false;
                _riseCamera = null;
                ClearCloudPuffs();
            }));
        }

        /// <summary>递归淡出场景内所有 CanvasLayer（UI 层），避免界面悬在空中。</summary>
        private void FadeLayers(Node node, Tween tween, float duration)
        {
            if (node is CanvasLayer layer)
            {
                tween.TweenProperty(layer, "modulate:a", 0f, duration * 0.75f)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            }

            foreach (var child in node.GetChildren())
            {
                FadeLayers(child, tween, duration);
            }
        }

        /// <summary>创建一层全屏云（独立 shader 实例，可单独控制密度与视差偏移）。</summary>
        private ColorRect AddCloudLayer(string name, float scale, float speed, Vector2 offset, float alpha)
        {
            var rect = new ColorRect
            {
                Name = name,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Visible = false,
            };

            var material = new ShaderMaterial
            {
                Shader = GD.Load<Shader>("res://gameAsset/shaders/screenCloudVeil.gdshader"),
            };
            material.SetShaderParameter("scale", scale);
            material.SetShaderParameter("speed", speed);
            material.SetShaderParameter("uv_offset", offset);
            material.SetShaderParameter("layer_alpha", alpha);
            material.SetShaderParameter("density", 0.0f);

            rect.Material = material;
            AddChild(rect);
            rect.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

            _cloudLayers.Add((rect, material));
            return rect;
        }

        public override void _Process(double delta)
        {
            // 云团始终面向相机，形成穿透感
            if (_riseCamera == null || !IsInstanceValid(_riseCamera) || !_riseCamera.IsInsideTree())
            {
                return;
            }

            var cameraPosition = _riseCamera.GlobalPosition;
            foreach (var puff in _cloudPuffs)
            {
                if (!IsInstanceValid(puff) || !puff.IsInsideTree())
                {
                    continue;
                }

                puff.LookAtFromPosition(puff.GlobalPosition, cameraPosition, Vector3.Up);
            }
        }

        /// <summary>播放"雪堆满屏幕 → 切换场景 → 雪散去"的转场（单条 Tween 串行，避免 async 失效）。</summary>
        public void Play(string scenePath, bool cameraMove = true)
        {
            if (_busy)
            {
                return;
            }

            _busy = true;
            _veil.Visible = true;
            _veil.Color = new Color(_veil.Color.R, _veil.Color.G, _veil.Color.B, 0f);
            _snow.Modulate = Colors.White;
            _snow.Emitting = true;

            // 镜头运动：升到高空并转为俯视；进入训练室时不需要
            var moveCamera = cameraMove && !scenePath.Contains("trainingRoom");
            var camera = moveCamera ? FindActiveCamera(GetTree().Root) : null;
            if (camera != null)
            {
                var startPos = camera.GlobalPosition;
                var startRot = camera.Rotation;

                // 航拍式运动：抬高 + 后退远离神社，同时转为俯瞰
                var forward = -camera.GlobalTransform.Basis.Z;
                forward.Y = 0f;
                forward = forward.LengthSquared() > 0.001f ? forward.Normalized() : Vector3.Forward;

                // 控制后撤距离，让神社在画面里占合适比例，不出现大片空白
                var aerial = startPos + Vector3.Up * 40f - forward * 46f;

                var camTween = CreateTween().SetParallel();
                camTween.TweenProperty(camera, "global_position", aerial, 1.25f)
                    .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
                camTween.TweenMethod(Callable.From<Vector3>(v => camera.Rotation = v),
                        startRot,
                        new Vector3(Mathf.DegToRad(-40f), startRot.Y, 0f),
                        1.25f)
                    .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
            }

            var tween = CreateTween();

            // 1) 有镜头运动时留足时间；无镜头运动（如返回主菜单）则快速进入
            tween.TweenInterval(moveCamera ? 1.0f : 0.28f);

            // 2) 白色雪幕淡入
            tween.TweenProperty(_veil, "color:a", 1f, moveCamera ? 0.3f : 0.2f)
                .SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);

            // 3) 切场景（此时整屏已被雪幕覆盖）
            tween.TweenCallback(Callable.From(() =>
            {
                _snow.Emitting = false;   // 切场景瞬间停止生成
                GetTree().Paused = false;
                var error = GetTree().ChangeSceneToFile(scenePath);
                if (error != Error.Ok)
                {
                    GD.PushError($"SceneTransition: 无法切换到 {scenePath} ({error})");
                }
            }));

            // 4) 等两帧让新场景就绪，然后雪幕淡出
            // 雪花在 0.25s 内迅速淡成透明
            tween.TweenProperty(_snow, "modulate:a", 0f, 0.25f)
                .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            tween.TweenInterval(0.05f);
            tween.TweenProperty(_veil, "color:a", 0f, moveCamera ? 0.42f : 0.3f)
                .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            tween.TweenCallback(Callable.From(() =>
            {
                _snow.Emitting = false;
                _snow.Modulate = Colors.White;   // 复位，下次转场重新可见
                // 三层不同尺度/速度/透明度的云叠加，形成纵深
            // 远 → 近 五层，层次更密
            _cloud = AddCloudLayer("CloudFar", 0.90f, 0.015f, new Vector2(0.10f, 0.05f), 0.45f);
            _cloudMaterial = _cloudLayers[_cloudLayers.Count - 1].Mat;

            AddCloudLayer("CloudFarMid", 1.35f, 0.028f, new Vector2(-0.16f, 0.08f), 0.62f);
            AddCloudLayer("CloudMid", 2.00f, 0.045f, new Vector2(0.24f, -0.12f), 0.75f);
            AddCloudLayer("CloudNearMid", 2.70f, 0.065f, new Vector2(-0.30f, 0.16f), 0.86f);
            AddCloudLayer("CloudNear", 3.60f, 0.090f, new Vector2(0.38f, -0.20f), 0.95f);

            // 纯白遮罩：切换场景那一帧用它保证 100% 不透明，避免看到 3D 背景
            _white = new ColorRect
            {
                Name = "SolidWhite",
                Color = new Color(1f, 1f, 1f, 0f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            AddChild(_white);
            _white.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            _white.Visible = false;

            _veil.Visible = false;
                _busy = false;
            }));
        }
    }
}
