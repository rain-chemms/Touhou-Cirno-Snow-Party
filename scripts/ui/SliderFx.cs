using Godot;

namespace CirnoSnowParty.UI
{
    /// <summary>滑块动效：按下/拖动时整体轻微放大，松开回弹。</summary>
    public partial class SliderFx : HSlider
    {
        [Export] public float PressScale { get; set; } = 1.02f;
        [Export] public float Duration { get; set; } = 0.12f;

        private Tween _tween;
        private Vector2 _restScale = Vector2.One;

        public override void _Ready()
        {
            _restScale = Scale;
            PivotOffset = Size / 2f;

            MouseEntered += () => Animate(_restScale * 1.01f);
            MouseExited += () => Animate(_restScale);
            DragStarted += () => Animate(_restScale * PressScale);
            DragEnded += _ => Animate(_restScale);
        }

        private void Animate(Vector2 target)
        {
            _tween?.Kill();
            _tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
            _tween.TweenProperty(this, "scale", target, Duration);
        }
    }
}
