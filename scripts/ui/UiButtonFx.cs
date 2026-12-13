using Godot;

namespace CirnoSnowParty.UI
{
    /// <summary>
    /// 按钮果冻动效：悬停放大 + 随机小角度旋转，按下回弹，配 UI 音效。
    /// 参数来自《Touhou Cirno Snowball Fight》策划案 9.4 节（参考视频的动效规则）。
    /// </summary>
    [GlobalClass]
    public partial class UiButtonFx : Button
    {
        [Export(PropertyHint.Range, "1.0,1.4,0.01")] public float HoverScale { get; set; } = 1.2f;
        [Export(PropertyHint.Range, "0,10,0.5")] public float HoverTiltDegrees { get; set; } = 5f;
        [Export(PropertyHint.Range, "0.05,0.6,0.01")] public float ScaleDuration { get; set; } = 0.2f;
        [Export(PropertyHint.Range, "0.05,0.4,0.01")] public float TiltDuration { get; set; } = 0.1f;
        [Export] public bool PlaySounds { get; set; } = true;

        private Tween _scaleTween;
        private Tween _tiltTween;
        private Vector2 _restScale = Vector2.One;
        private float _restRotation;
        private AudioStreamPlayer _audio;
        private AudioStream _hoverSound;
        private AudioStream _pressSound;

        public override void _Ready()
        {
            _restScale = Scale;
            _restRotation = RotationDegrees;
            PivotOffset = Size / 2f;

            MouseEntered += OnHover;
            MouseExited += OnUnhover;
            ButtonDown += OnPressDown;
            ButtonUp += OnPressUp;

            if (!PlaySounds)
            {
                return;
            }

            _hoverSound = GD.Load<AudioStream>("res://gameAsset/audios/ui/ui_hover.ogg");
            _pressSound = GD.Load<AudioStream>("res://gameAsset/audios/ui/ui_press.ogg");
            _audio = new AudioStreamPlayer { Bus = "SFX", VolumeDb = -6f };
            AddChild(_audio);
        }

        /// <summary>外部触发一次按下反馈（音效 + 回弹），用于右键等非左键操作。</summary>
        public void PlayPressFeedback()
        {
            Play(_pressSound);

            _scaleTween?.Kill();
            _scaleTween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            _scaleTween.TweenProperty(this, "scale", _restScale * 0.95f, 0.08f);
            _scaleTween.TweenProperty(this, "scale", _restScale * HoverScale, 0.15f)
                .SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
        }

        private void Play(AudioStream stream)
        {
            if (_audio == null || stream == null)
            {
                return;
            }

            _audio.Stream = stream;
            _audio.Play();
        }

        private void OnHover()
        {
            Play(_hoverSound);
            PivotOffset = Size / 2f;

            var target = _restScale * HoverScale;
            _scaleTween?.Kill();
            _scaleTween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
            _scaleTween.TweenProperty(this, "scale", target, ScaleDuration);

            var direction = GD.Randf() > 0.5f ? 1f : -1f;
            var tilt = _restRotation + direction * HoverTiltDegrees;
            _tiltTween?.Kill();
            _tiltTween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
            _tiltTween.TweenProperty(this, "rotation_degrees", tilt, TiltDuration);
        }

        private void OnUnhover()
        {
            _scaleTween?.Kill();
            _scaleTween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            _scaleTween.TweenProperty(this, "scale", _restScale, ScaleDuration);

            _tiltTween?.Kill();
            _tiltTween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            _tiltTween.TweenProperty(this, "rotation_degrees", _restRotation, TiltDuration).SetDelay(0.1f);
        }

        private void OnPressDown()
        {
            Play(_pressSound);
            _scaleTween?.Kill();
            _scaleTween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            _scaleTween.TweenProperty(this, "scale", _restScale * 0.95f, 0.08f);
        }

        private void OnPressUp()
        {
            _scaleTween?.Kill();
            _scaleTween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
            _scaleTween.TweenProperty(this, "scale", _restScale * HoverScale, 0.15f);
        }
    }
}
