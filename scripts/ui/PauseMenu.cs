using Godot;

namespace CirnoSnowParty.UI
{
    /// <summary>局内暂停面板：ESC 打开右侧设置面板，内容随模式变化。</summary>
    public partial class PauseMenu : CanvasLayer
    {
        [Export] public string TitleText { get; set; } = "有点累了…";

        private Control _root;
        private Control _dim;
        private Control _panel;
        private VBoxContainer _list;
        private bool _open;
        private bool _busy;
        private Vector2 _panelHome;
        private Tween _tween;

        public override void _Ready()
        {
            Layer = 20;
            ProcessMode = ProcessModeEnum.Always;

            _root = GetNodeOrNull<Control>("Root");
            _dim = GetNodeOrNull<Control>("Root/Dim");
            _panel = GetNodeOrNull<Control>("Root/Panel");
            _list = GetNodeOrNull<VBoxContainer>("Root/Panel/Content/Options");

            if (_panel != null)
            {
                _panelHome = _panel.Position;
            }

            if (_root != null)
            {
                _root.Visible = false;
            }

            SetPaused(false);
        }

        public override void _Input(InputEvent @event)
        {
            if (@event.IsActionPressed("ui_cancel"))
            {
                Toggle();
                GetViewport().SetInputAsHandled();
            }
        }

        private void Toggle()
        {
            if (_busy)
            {
                return;   // 动画进行中忽略，避免位置累积偏移
            }

            if (_open)
            {
                Close();
            }
            else
            {
                Open();
            }
        }

        public void Open()
        {
            _open = true;
            _root.Visible = true;
            SetPaused(true);

            _busy = true;
            _dim.Modulate = new Color(1f, 1f, 1f, 0f);
            _panel.Position = _panelHome + new Vector2(420f, 0f);   // 始终从基准位置出发
            _panel.Modulate = new Color(1f, 1f, 1f, 0f);

            _tween?.Kill();
            _tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad).SetParallel(true);
            _tween.TweenProperty(_dim, "modulate:a", 0.55f, 0.28f);
            _tween.TweenProperty(_panel, "modulate:a", 1f, 0.24f);
            _tween.TweenProperty(_panel, "position:x", _panelHome.X, 0.34f)
                .SetTrans(Tween.TransitionType.Quint);
            _tween.Chain().TweenCallback(Callable.From(() => _busy = false));
        }

        public void Close()
        {
            _open = false;

            _busy = true;
            _tween?.Kill();
            _tween = CreateTween().SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad).SetParallel(true);
            _tween.TweenProperty(_dim, "modulate:a", 0f, 0.18f);
            _tween.TweenProperty(_panel, "modulate:a", 0f, 0.18f);
            _tween.TweenProperty(_panel, "position:x", _panelHome.X + 420f, 0.22f);
            _tween.Chain().TweenCallback(Callable.From(() =>
            {
                _root.Visible = false;
                _panel.Position = _panelHome;   // 复位，避免下次打开偏移
                SetPaused(false);
                _busy = false;
            }));
        }

        private void SetPaused(bool paused)
        {
            GetTree().Paused = paused;
            if (_panel != null)
            {
                _panel.ProcessMode = ProcessModeEnum.Always;
            }
        }

        public void OnContinuePressed()
        {
            Close();
        }

        public void OnMainMenuPressed()
        {
            // 先恢复时间，再走"雪覆盖 → 切场景 → 雪散去"的转场
            GetTree().Paused = false;

            var transition = CirnoSnowParty.Core.SceneTransition.Instance;
            if (transition == null)
            {
                // autoload 未生效时按需创建，保证转场始终存在
                transition = new CirnoSnowParty.Core.SceneTransition();
                GetTree().Root.AddChild(transition);
            }

            // 房主/客户端离开房间时关闭联机连接，客机会收到断开并显示房间关闭
            CirnoSnowParty.Core.NetworkManager.Instance?.Leave();

            transition.Play("res://scenes/ui/screens/mainMenu.tscn", cameraMove: false);
        }

        public void SetTitle(string text)
        {
            if (GetNodeOrNull<Label>("Root/Panel/Content/Title") is { } label)
            {
                label.Text = text;
            }
        }
    }
}
