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

            _veil.Visible = false;
            _snow.Emitting = false;
        }

        /// <summary>播放"雪堆满屏幕 → 切换场景 → 雪散去"的转场（单条 Tween 串行，避免 async 失效）。</summary>
        public void Play(string scenePath)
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

            var tween = CreateTween();

            // 1) 下雪 0.9s，让雪片铺满画面
            tween.TweenInterval(0.5f);

            // 2) 白色雪幕淡入
            tween.TweenProperty(_veil, "color:a", 1f, 0.32f)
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
            tween.TweenProperty(_veil, "color:a", 0f, 0.42f)
                .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            tween.TweenCallback(Callable.From(() =>
            {
                _snow.Emitting = false;
                _snow.Modulate = Colors.White;   // 复位，下次转场重新可见
                _veil.Visible = false;
                _busy = false;
            }));
        }
    }
}
