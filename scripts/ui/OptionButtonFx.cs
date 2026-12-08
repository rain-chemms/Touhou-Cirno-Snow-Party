using Godot;

namespace CirnoSnowParty.UI
{
    /// <summary>下拉按钮动效：悬停放大、按下回弹、展开时轻微弹跳。</summary>
    public partial class OptionButtonFx : OptionButton
    {
        [Export] public float HoverScale { get; set; } = 1.03f;
        [Export] public float PressScale { get; set; } = 0.97f;
        [Export] public float Duration { get; set; } = 0.14f;

        private Tween _tween;
        private Vector2 _restScale = Vector2.One;

        public override void _Ready()
        {
            _restScale = Scale;
            PivotOffset = Size / 2f;

            MouseEntered += () => Animate(_restScale * HoverScale, Tween.TransitionType.Back);
            MouseExited += () => Animate(_restScale, Tween.TransitionType.Quad);
            ButtonDown += () => Animate(_restScale * PressScale, Tween.TransitionType.Quad);
            ButtonUp += () => Animate(_restScale * HoverScale, Tween.TransitionType.Back);
            var menu = GetPopup();
            if (menu != null)
            {
                // 接管关闭流程：选中后不立即隐藏，先播收回动画
                menu.HideOnItemSelection = false;
                menu.AboutToPopup += OnAboutToPopup;
                menu.IndexPressed += OnMenuIndexPressed;
            }
        }

        private void OnAboutToPopup()
        {
            CallDeferred(nameof(PlayOpen));
            PivotOffset = Size / 2f;
            var popup = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
            popup.TweenProperty(this, "scale", _restScale * 1.05f, 0.1f);
            popup.TweenProperty(this, "scale", _restScale * HoverScale, 0.14f);
        }

        /// <summary>展开动画：下拉菜单从上方 14px 处 Q 弹滑入。</summary>
        private void PlayOpen()
        {
            var popup = GetPopup();
            if (popup == null)
            {
                return;
            }

            var target = popup.Position;
            popup.Position = target - new Vector2I(0, 14);
            var tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
            tween.TweenProperty(popup, "position", target, 0.2f);
        }

        /// <summary>选中后手动收回：向上滑出 12px 再隐藏。</summary>
        private void OnMenuIndexPressed(long index)
        {
            var menu = GetPopup();
            if (menu == null)
            {
                return;
            }

            var start = menu.Position;
            var tween = CreateTween().SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Back);
            tween.TweenProperty(menu, "position", start - new Vector2I(0, 12), 0.14f);
            tween.TweenCallback(Callable.From(() =>
            {
                menu.Position = start;
                menu.Hide();
            }));

            Select((int)index);
            EmitSignal("item_selected", index);
        }

        private void Animate(Vector2 target, Tween.TransitionType transition)
        {
            _tween?.Kill();
            _tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(transition);
            _tween.TweenProperty(this, "scale", target, Duration);
        }
    }
}
