using Godot;
using CirnoSnowParty.Localization;

namespace CirnoSnowParty.UI
{
    /// <summary>设置面板：视频显示 / 音频设置两个分类，处理分辨率、垂直同步、全屏、本地化与音量。</summary>
    public partial class SettingsPanel : Control
    {
        private static readonly (string label, Vector2I size)[] Resolutions =
        {
            ("1280 x 720", new Vector2I(1280, 720)),
            ("1600 x 900", new Vector2I(1600, 900)),
            ("1920 x 1080", new Vector2I(1920, 1080)),
            ("2560 x 1440", new Vector2I(2560, 1440)),
        };

        private static readonly string[] LocaleCodes = { "en", "zh_CN", "zh_TW", "ja", "ko" };
        private static readonly string[] LocaleNames = { "English", "简体中文", "繁體中文", "日本語", "한국어" };

        private Control _videoPage;
        private Control _audioPage;
        private Button _videoTab;
        private Button _audioTab;
        private OptionButton _resolution;
        private CheckBox _vsync;
        private CheckBox _fullscreen;
        private OptionButton _locale;
        private HSlider _master;
        private HSlider _music;
        private HSlider _sfx;
        private Button _keyTab;
        private Control _keyPage;
        private VBoxContainer _keyList;
        private string _listeningAction;

        public override void _Ready()
        {
            _videoPage = GetNodeOrNull<Control>("%VideoPage");
            _audioPage = GetNodeOrNull<Control>("%AudioPage");
            _videoTab = GetNodeOrNull<Button>("%VideoTab");
            _audioTab = GetNodeOrNull<Button>("%AudioTab");
            _resolution = GetNodeOrNull<OptionButton>("%ResolutionOption");
            _vsync = GetNodeOrNull<CheckBox>("%VsyncCheck");
            _fullscreen = GetNodeOrNull<CheckBox>("%FullscreenCheck");
            _locale = GetNodeOrNull<OptionButton>("%LocaleOption");
            _master = GetNodeOrNull<HSlider>("%MasterSlider");
            _music = GetNodeOrNull<HSlider>("%MusicSlider");
            _sfx = GetNodeOrNull<HSlider>("%SfxSlider");

            _keyTab = GetNodeOrNull<Button>("%KeyTab");
            _keyPage = GetNodeOrNull<Control>("%KeyPage");
            _keyList = GetNodeOrNull<VBoxContainer>("%KeyList");

            BuildResolutionOptions();
            BuildKeyRows();
            BuildLocaleOptions();
            LoadCurrentValues();
            ShowTab(true);

            if (_videoTab != null)
            {
                _videoTab.Pressed += () => ShowTab(true);
            }

            if (_audioTab != null)
            {
                _audioTab.Pressed += () => ShowTab(false);
            }

            if (_keyTab != null)
            {
                _keyTab.Pressed += ShowKeys;
            }

            if (_resolution != null)
            {
                _resolution.ItemSelected += OnResolutionSelected;
            }

            if (_vsync != null)
            {
                _vsync.Toggled += OnVsyncToggled;
            }

            if (_fullscreen != null)
            {
                _fullscreen.Toggled += OnFullscreenToggled;
            }

            if (_locale != null)
            {
                _locale.ItemSelected += OnLocaleSelected;
            }

            HookPress(_videoTab);
            HookPress(_audioTab);
            HookPress(_vsync);
            HookPress(_fullscreen);

            if (_master != null)
            {
                _master.ValueChanged += value => ApplyBusVolume("Master", value);
            }

            if (_music != null)
            {
                _music.ValueChanged += value => ApplyBusVolume("Music", value);
            }

            if (_sfx != null)
            {
                _sfx.ValueChanged += value => ApplyBusVolume("SFX", value);
            }
        }

        /// <summary>给按钮/勾选框加按下回弹动效（直接在脚本里做，避免改节点类型）。</summary>
        private void HookPress(Control control)
        {
            if (control == null)
            {
                return;
            }

            control.PivotOffset = control.Size / 2f;
            var baseScale = control.Scale;

            void Play(Vector2 target)
            {
                var tween = control.CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
                tween.TweenProperty(control, "scale", target, 0.1f);
            }

            if (control is BaseButton button)
            {
                button.ButtonDown += () => Play(baseScale * 0.96f);
                button.ButtonUp += () => Play(baseScale);
                button.MouseExited += () => Play(baseScale);
            }
        }

        private void ShowKeys()
        {
            if (_videoPage != null) _videoPage.Visible = false;
            if (_audioPage != null) _audioPage.Visible = false;
            if (_keyPage != null) _keyPage.Visible = true;
            if (_videoTab != null) _videoTab.Disabled = false;
            if (_audioTab != null) _audioTab.Disabled = false;
            if (_keyTab != null) _keyTab.Disabled = true;
        }

        private void BuildKeyRows()
        {
            if (_keyList == null) return;
            foreach (var child in _keyList.GetChildren()) child.QueueFree();

            foreach (var (action, _, label) in CirnoSnowParty.Core.InputBindings.Defaults)
            {
                var row = new HBoxContainer();
                row.AddThemeConstantOverride("separation", 12);
                var name = new Label { Text = label, CustomMinimumSize = new Vector2(200, 0), SizeFlagsVertical = SizeFlags.ShrinkCenter };
                var button = new Button { Text = CirnoSnowParty.Core.InputBindings.KeyName(CirnoSnowParty.Core.InputBindings.GetBinding(action)), CustomMinimumSize = new Vector2(160, 44) };
                var captured = action;
                button.Pressed += () =>
                {
                    _listeningAction = captured;
                    button.Text = "按键…";
                };
                row.AddChild(name);
                row.AddChild(button);
                _keyList.AddChild(row);
            }
        }

        public override void _Input(InputEvent @event)
        {
            if (string.IsNullOrEmpty(_listeningAction) || @event is not InputEventKey { Pressed: true } keyEvent)
            {
                return;
            }

            CirnoSnowParty.Core.InputBindings.SetBinding(_listeningAction, keyEvent.PhysicalKeycode);
            _listeningAction = null;
            BuildKeyRows();
            GetViewport().SetInputAsHandled();
        }

        private void ShowTab(bool video)
        {
            var incoming = video ? _videoPage : _audioPage;
            var outgoing = video ? _audioPage : _videoPage;

            if (incoming != null)
            {
                incoming.Visible = true;
                incoming.Modulate = new Color(1f, 1f, 1f, 0f);
            }

            if (outgoing != null && outgoing.Visible)
            {
                var fade = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
                fade.SetParallel(true);
                if (incoming != null)
                {
                    fade.TweenProperty(incoming, "modulate:a", 1f, 0.2f);
                }

                fade.TweenProperty(outgoing, "modulate:a", 0f, 0.14f);
                fade.Chain().TweenCallback(Callable.From(() =>
                {
                    outgoing.Visible = false;
                    outgoing.Modulate = Colors.White;
                }));
            }
            else if (incoming != null)
            {
                var show = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
                show.TweenProperty(incoming, "modulate:a", 1f, 0.2f);
            }

            if (_videoTab != null)
            {
                _videoTab.Disabled = video;
            }

            if (_audioTab != null)
            {
                _audioTab.Disabled = !video;
            }
        }

        private void BuildResolutionOptions()
        {
            if (_resolution == null)
            {
                return;
            }

            _resolution.Clear();
            foreach (var (label, _) in Resolutions)
            {
                _resolution.AddItem(label);
            }
        }

        private void BuildLocaleOptions()
        {
            if (_locale == null)
            {
                return;
            }

            _locale.Clear();
            foreach (var name in LocaleNames)
            {
                _locale.AddItem(name);
            }
        }

        private void LoadCurrentValues()
        {
            var window = DisplayServer.WindowGetSize();
            var index = 0;
            for (var i = 0; i < Resolutions.Length; i++)
            {
                if (Resolutions[i].size == window)
                {
                    index = i;
                }
            }

            if (_resolution != null)
            {
                _resolution.Selected = index;
            }

            if (_vsync != null)
            {
                _vsync.ButtonPressed = DisplayServer.WindowGetVsyncMode() != DisplayServer.VSyncMode.Disabled;
            }

            if (_fullscreen != null)
            {
                _fullscreen.ButtonPressed = DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen;
            }

            if (_locale != null)
            {
                _locale.Selected = System.Array.IndexOf(LocaleCodes, LocaleManager.Current);
            }

            HookPress(_videoTab);
            HookPress(_audioTab);
            HookPress(_vsync);
            HookPress(_fullscreen);

            if (_master != null)
            {
                _master.Value = BusVolume("Master");
            }

            if (_music != null)
            {
                _music.Value = BusVolume("Music");
            }

            if (_sfx != null)
            {
                _sfx.Value = BusVolume("SFX");
            }
        }

        private static float BusVolume(string bus)
        {
            var index = AudioServer.GetBusIndex(bus);
            if (index < 0)
            {
                return 1f;
            }

            return Mathf.DbToLinear(AudioServer.GetBusVolumeDb(index));
        }

        private static void ApplyBusVolume(string bus, double linear)
        {
            var index = AudioServer.GetBusIndex(bus);
            if (index < 0)
            {
                return;
            }

            AudioServer.SetBusVolumeDb(index, Mathf.LinearToDb((float)linear));
        }

        private void OnResolutionSelected(long index)
        {
            if (index < 0 || index >= Resolutions.Length)
            {
                return;
            }

            var size = Resolutions[index].size;
            DisplayServer.WindowSetSize(size);

            var screen = DisplayServer.WindowGetCurrentScreen();
            var screenSize = DisplayServer.ScreenGetSize(screen);
            DisplayServer.WindowSetPosition((screenSize - size) / 2);
        }

        private static void OnVsyncToggled(bool enabled)
        {
            DisplayServer.WindowSetVsyncMode(enabled ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        }

        private static void OnFullscreenToggled(bool enabled)
        {
            DisplayServer.WindowSetMode(enabled ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
        }

        private void OnLocaleSelected(long index)
        {
            if (index < 0 || index >= LocaleCodes.Length)
            {
                return;
            }

            LocaleManager.Apply(LocaleCodes[index]);
        }
    }
}
