using Godot;

namespace CirnoSnowParty.UI
{
    /// <summary>滑块动效：只让拖动按钮（grabber）缩放跳动，滑条本体保持不动。</summary>
    public partial class SliderFx : HSlider
    {
        [Export] public float HoverScale { get; set; } = 1.12f;
        [Export] public float PressScale { get; set; } = 1.32f;
        [Export] public float Duration { get; set; } = 0.16f;

        private Tween _tween;
        private TextureRect _grabber;
        private Vector2 _grabberSize = new(24, 24);
        private bool _held;
        private bool _dragging;
        private float _pressX;

        public override void _Ready()
        {
            var icon = GetThemeIcon("grabber");
            if (icon != null)
            {
                _grabberSize = icon.GetSize();
            }

            // 用叠加节点代替内置 grabber，才能单独缩放它
            if (icon != null)
            {
                _grabber = new TextureRect
                {
                    Name = "GrabberFx",
                    Texture = icon,
                    Size = _grabberSize,
                    PivotOffset = _grabberSize / 2f,
                    MouseFilter = MouseFilterEnum.Ignore,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                };
                AddChild(_grabber);

                var transparent = new ImageTexture();
                var image = Image.CreateEmpty(1, 1, false, Image.Format.Rgba8);
                image.Fill(new Color(0, 0, 0, 0));
                transparent.SetImage(image);
                AddThemeIconOverride("grabber", transparent);
                AddThemeIconOverride("grabber_highlight", transparent);
                AddThemeIconOverride("grabber_disabled", transparent);
            }

            MouseEntered += () => Animate(HoverScale);
            MouseExited += () => Animate(1f);
            DragStarted += () => Animate(PressScale);
            DragEnded += _ => Animate(1.05f);
        }

        public override void _Process(double delta)
        {
            if (_grabber == null)
            {
                return;
            }

            var span = MaxValue - MinValue;
            var ratio = span <= 0.0001 ? 0.0 : Mathf.Clamp((Value - MinValue) / span, 0.0, 1.0);
            var travel = Mathf.Max(Size.X - _grabberSize.X, 0f);
            _grabber.Position = new Vector2((float)ratio * travel, (Size.Y - _grabberSize.Y) / 2f);
        }

        /// <summary>按下不立即跳值：鼠标移动超过 3px 后才开始跟随，并接管整个拖动过程。</summary>
        public override void _GuiInput(InputEvent @event)
        {
            const float Threshold = 3f;

            switch (@event)
            {
                case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                {
                    if (button.Pressed)
                    {
                        _pressX = GetLocalMousePosition().X;
                        _dragging = false;
                        _held = true;
                        AcceptEvent();
                    }
                    else
                    {
                        _held = false;
                        _dragging = false;
                        AcceptEvent();
                    }

                    return;
                }

                case InputEventMouseMotion when _held:
                {
                    var x = GetLocalMousePosition().X;
                    if (!_dragging && Mathf.Abs(x - _pressX) < Threshold)
                    {
                        AcceptEvent();   // 还没超过阈值，先不动
                        return;
                    }

                    _dragging = true;
                    SetValueFromLocalX(x);
                    AcceptEvent();
                    return;
                }
            }

            base._GuiInput(@event);
        }

        private void SetValueFromLocalX(float localX)
        {
            var travel = Mathf.Max(Size.X - _grabberSize.X, 1f);
            var ratio = Mathf.Clamp((localX - _grabberSize.X / 2f) / travel, 0f, 1f);
            Value = MinValue + ratio * (MaxValue - MinValue);
        }

        private void Animate(float targetScale)
        {
            if (_grabber == null)
            {
                return;
            }

            _tween?.Kill();

            // 松开时用 Elastic 收尾，做出"Q 弹"的抖动回弹
            _tween = targetScale <= 1.06f
                ? CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Elastic)
                : CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);

            _tween.TweenProperty(_grabber, "scale", Vector2.One * targetScale, Duration);
        }
    }
}
