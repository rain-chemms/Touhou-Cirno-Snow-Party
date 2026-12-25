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
        private ToggleSwitch _vsync;
        private ToggleSwitch _fullscreen;
        private OptionButton _locale;
        private HSlider _master;
        private HSlider _music;
        private HSlider _sfx;
        private Button _keyTab;
        private BaseButton _listeningButton;
        private AudioStreamPlayer _uiAudio;
        private AudioStream _hoverSound;
        private AudioStream _pressSound;
        private const float HoverScale = 1.05f;          // 设置面板按钮只轻微放大，避免溢出面框
        private const float HoverTiltDegrees = 1.2f;     // 倾斜幅度压小
        private string _listeningPrev;
        private Control _keyPage;
        private VBoxContainer _keyList;
        private string _listeningAction;

        public override void _Ready()
        {
            CirnoSnowParty.Core.AudioBusSetup.EnsureBuses();
            CirnoSnowParty.Core.InputBindings.EnsureDefaults();

            _videoPage = GetNodeOrNull<Control>("%VideoPage");
            _audioPage = GetNodeOrNull<Control>("%AudioPage");
            _videoTab = GetNodeOrNull<Button>("%VideoTab");
            _audioTab = GetNodeOrNull<Button>("%AudioTab");
            _resolution = GetNodeOrNull<OptionButton>("%ResolutionOption");
            _vsync = ReplaceWithToggle("%VsyncCheck");
            _fullscreen = ReplaceWithToggle("%FullscreenCheck");
            _locale = GetNodeOrNull<OptionButton>("%LocaleOption");
            _master = GetNodeOrNull<HSlider>("%MasterSlider");
            _music = GetNodeOrNull<HSlider>("%MusicSlider");
            _sfx = GetNodeOrNull<HSlider>("%SfxSlider");

            _keyTab = GetNodeOrNull<Button>("%KeyTab");
            _keyPage = GetNodeOrNull<Control>("%KeyPage");
            _keyList = GetNodeOrNull<VBoxContainer>("%KeyList");

            BuildResolutionOptions();
            BuildKeyRows();
            BuildResetKeyButton();
            BuildLocaleOptions();
            LoadCurrentValues();
            ShowPanel(0);

            if (_videoTab != null)
            {
                _videoTab.Pressed += () => ShowPanel(0);
            }

            if (_audioTab != null)
            {
                _audioTab.Pressed += () => ShowPanel(1);
            }

            if (_keyTab != null)
            {
                _keyTab.Pressed += () => ShowPanel(2);
            }

            if (_resolution != null)
            {
                _resolution.ItemSelected += OnResolutionSelected;
                _resolution.GetPopup().AboutToPopup += () => { };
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

            _hoverSound = GD.Load<AudioStream>("res://gameAsset/audios/ui/ui_hover.ogg");
            _pressSound = GD.Load<AudioStream>("res://gameAsset/audios/ui/ui_press.ogg");

            HookPress(_videoTab);
            HookPress(_audioTab);
            HookPress(_keyTab);
            HookPress(_resolution);
            HookPress(_locale);
            HookPress(GetNodeOrNull<Control>("Panel/Content/BackButton"));   // Back 按钮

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

        /// <summary>把场景里的 CheckBox 换成只让图标可点的拨动开关。</summary>
        private ToggleSwitch ReplaceWithToggle(string uniqueName)
        {
            var old = GetNodeOrNull<CheckBox>(uniqueName);
            if (old == null)
            {
                return null;
            }

            var parent = old.GetParent();
            var toggle = new ToggleSwitch
            {
                Name = old.Name + "Switch",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,   // 各占半行
            };

            var text = old.Text;
            var index = old.GetIndex();
            var pressed = old.ButtonPressed;

            parent.AddChild(toggle);
            parent.MoveChild(toggle, index);
            toggle.Text = text;
            toggle.ButtonPressed = pressed;

            old.QueueFree();
            return toggle;
        }

        /// <summary>与主菜单一致的果冻动效：悬停放大 + 随机倾斜，按下回弹，配 UI 音效。</summary>
        private void HookPress(Control control)
        {
            if (control == null || control.HasMeta("_fxHooked"))
            {
                return;
            }

            control.SetMeta("_fxHooked", true);

            var restScale = control.Scale;
            var restRotation = control.RotationDegrees;
            Tween scaleTween = null;
            Tween tiltTween = null;

            void SyncPivot()
            {
                control.PivotOffset = control.Size / 2f;
            }

            SyncPivot();
            control.Resized += SyncPivot;

            void AnimateScale(Vector2 target, float duration, Tween.TransitionType trans)
            {
                SyncPivot();
                scaleTween?.Kill();
                scaleTween = control.CreateTween().SetEase(Tween.EaseType.Out).SetTrans(trans);
                scaleTween.TweenProperty(control, "scale", target, duration);
            }

            void AnimateTilt(float target, float duration, Tween.TransitionType trans, float delay = 0f)
            {
                tiltTween?.Kill();
                tiltTween = control.CreateTween().SetEase(Tween.EaseType.Out).SetTrans(trans);
                tiltTween.TweenProperty(control, "rotation_degrees", target, duration).SetDelay(delay);
            }

            if (control is not BaseButton button)
            {
                return;
            }

            button.MouseEntered += () =>
            {
                PlayUiSound(_hoverSound);
                AnimateScale(restScale * HoverScale, 0.2f, Tween.TransitionType.Back);
                var direction = GD.Randf() > 0.5f ? 1f : -1f;
                AnimateTilt(restRotation + direction * HoverTiltDegrees, 0.1f, Tween.TransitionType.Back);
            };

            button.MouseExited += () =>
            {
                AnimateScale(restScale, 0.2f, Tween.TransitionType.Quad);
                AnimateTilt(restRotation, 0.1f, Tween.TransitionType.Quad, 0.1f);
            };

            button.ButtonDown += () =>
            {
                PlayUiSound(_pressSound);
                AnimateScale(restScale * 0.95f, 0.08f, Tween.TransitionType.Quad);
            };

            button.ButtonUp += () =>
            {
                AnimateScale(restScale * HoverScale, 0.15f, Tween.TransitionType.Quad);
            };
        }

        private void PlayUiSound(AudioStream stream)
        {
            if (stream == null)
            {
                return;
            }

            if (_uiAudio == null)
            {
                _uiAudio = new AudioStreamPlayer { Bus = "SFX", VolumeDb = -6f };
                AddChild(_uiAudio);
            }

            _uiAudio.Stream = stream;
            _uiAudio.Play();
        }

        private void ShowKeys()
        {
            if (_videoPage != null) _videoPage.Visible = false;
            if (_audioPage != null) _audioPage.Visible = false;
            if (_keyPage != null) _keyPage.Visible = false;
            if (_videoTab != null) _videoTab.Disabled = false;
            if (_audioTab != null) _audioTab.Disabled = false;
            if (_keyTab != null) _keyTab.Disabled = true;
        }

        private void BuildKeyRows()
        {
            if (_keyList == null) return;
            foreach (var child in _keyList.GetChildren()) child.QueueFree();

            // 关闭键位列表的横向滚动
            if (GetNodeOrNull<ScrollContainer>("Panel/Content/Pages/KeyPage/KeyScroll") is { } scroll)
            {
                scroll.HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled;
            }

            var entries = CirnoSnowParty.Core.InputBindings.Defaults;
            const int Columns = 2;

            for (var i = 0; i < entries.Length; i += Columns)
            {
                var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                row.AddThemeConstantOverride("separation", 24);

                for (var c = 0; c < Columns; c++)
                {
                    var index = i + c;
                    if (index < entries.Length)
                    {
                        row.AddChild(BuildKeyEntry(entries[index].action, entries[index].label));
                    }
                    else
                    {
                        row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
                    }
                }

                _keyList.AddChild(row);
            }
        }

        /// <summary>单个「名称 + 键帽」条目，内部居中。</summary>
        private Control BuildKeyEntry(string action, string label)
        {
            var entry = new HBoxContainer
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            entry.AddThemeConstantOverride("separation", 14);

            var nameLabel = new Label
            {
                Text = label,
                CustomMinimumSize = new Vector2(150, 0),
                SizeFlagsHorizontal = SizeFlags.ShrinkBegin | SizeFlags.ShrinkCenter,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            nameLabel.AddThemeFontSizeOverride("font_size", 20);

            var button = new TextureButton
            {
                Name = "Keycap_" + action,
                CustomMinimumSize = new Vector2(64, 64),
                IgnoreTextureSize = true,
                StretchMode = TextureButton.StretchModeEnum.KeepAspectCentered,
                TextureNormal = LoadKeyIcon(action),
                TooltipText = "点击后按下新按键",
            };

            button.Pressed += () =>
            {
                // 上一个监听中的按钮恢复原键帽
                if (_listeningButton != null && IsInstanceValid(_listeningButton))
                {
                    (_listeningButton as TextureButton)!.TextureNormal = string.IsNullOrEmpty(_listeningPrev)
                        ? LoadIconByName("empty")
                        : LoadKeyIcon(_listeningPrev);
                }

                _listeningAction = action;
                _listeningButton = button;
                _listeningPrev = action;
                button.TextureNormal = LoadIconByName("waiting");
            };

            // 名称固定在左侧，剩余空间里把键帽居中
            entry.AddChild(nameLabel);
            entry.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            entry.AddChild(button);
            entry.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
            HookKeycap(button);
            return entry;
        }

        /// <summary>按动作取当前绑定的键帽贴图。</summary>
        /// <summary>键位页底部的"恢复默认"按钮。</summary>
        private void BuildResetKeyButton()
        {
            if (_keyPage is not VBoxContainer box || box.GetNodeOrNull<Button>("ResetKeysButton") != null)
            {
                return;
            }

            var reset = new Button
            {
                Name = "ResetKeysButton",
                Text = "恢复默认",
                CustomMinimumSize = new Vector2(0, 64),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            reset.AddThemeFontSizeOverride("font_size", 24);
            ApplyDangerButtonStyle(reset);
            reset.Pressed += () =>
            {
                CirnoSnowParty.Core.InputBindings.ResetDefaults();
                BuildKeyRows();
            };
            HookPress(reset);
            box.AddChild(reset);
        }

        /// <summary>把“恢复默认”按钮套用项目已有的红色危险按钮样式。</summary>
        private static void ApplyDangerButtonStyle(Button button)
        {
            button.AddThemeStyleboxOverride("normal", CreateDangerButtonStyle("button_danger_normal.png"));
            button.AddThemeStyleboxOverride("hover", CreateDangerButtonStyle("button_danger_hover.png"));
            button.AddThemeStyleboxOverride("pressed", CreateDangerButtonStyle("button_danger_pressed.png"));
            button.AddThemeStyleboxOverride("disabled", CreateDangerButtonStyle("button_danger_disabled.png"));
        }

        private static StyleBoxTexture CreateDangerButtonStyle(string fileName)
        {
            return new StyleBoxTexture
            {
                Texture = GD.Load<Texture2D>($"res://gameAsset/textures/ui/buttons/{fileName}"),
                ContentMarginLeft = 30f,
                ContentMarginTop = 24f,
                ContentMarginRight = 30f,
                ContentMarginBottom = 24f,
                TextureMarginLeft = 24f,
                TextureMarginTop = 20f,
                TextureMarginRight = 24f,
                TextureMarginBottom = 20f,
            };
        }

        /// <summary>键帽悬停/按下的缩放与亮度反馈。</summary>
        private void HookKeycap(BaseButton button)
        {
            button.Resized += () => button.PivotOffset = button.Size / 2f;

            void Animate(Vector2 scale, Color tint, float duration, Tween.TransitionType trans)
            {
                button.PivotOffset = button.Size / 2f;
                var tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(trans).SetParallel(true);
                tween.TweenProperty(button, "scale", scale, duration);
                tween.TweenProperty(button, "modulate", tint, duration);
            }

            button.MouseEntered += () => Animate(new Vector2(1.08f, 1.08f), new Color(1.12f, 1.12f, 1.12f), 0.12f, Tween.TransitionType.Quad);
            button.MouseExited += () => Animate(Vector2.One, Colors.White, 0.14f, Tween.TransitionType.Quad);
            button.ButtonDown += () => Animate(new Vector2(0.9f, 0.9f), new Color(0.82f, 0.88f, 0.95f), 0.06f, Tween.TransitionType.Quad);
            button.ButtonUp += () => Animate(new Vector2(1.04f, 1.04f), new Color(1.06f, 1.06f, 1.06f), 0.1f, Tween.TransitionType.Back);
        }

        private static Texture2D LoadKeyIcon(string action)
        {
            var key = CirnoSnowParty.Core.InputBindings.GetBinding(action);
            var name = CirnoSnowParty.Core.InputBindings.KeyName(key);
            return LoadIconByName(NormalizeKeyName(name));
        }

        private static Texture2D LoadIconByName(string name)
        {
            var path = $"res://gameAsset/textures/ui/keys/{name}.png";
            if (ResourceLoader.Exists(path))
            {
                return GD.Load<Texture2D>(path);
            }

            return GD.Load<Texture2D>("res://gameAsset/textures/ui/keys/empty.png");
        }

        /// <summary>把 "Space" / "Left Shift" 之类的键名归一化成贴图文件名。</summary>
        private static string NormalizeKeyName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return "empty";
            }

            var s = raw.Trim().ToLowerInvariant().Replace(" ", "").Replace("_", "");
            s = s switch
            {
                "space" or " " => "space",
                "shift" or "leftshift" or "rightshift" => "shift",
                "ctrl" or "control" or "leftctrl" or "rightctrl" => "ctrl",
                "alt" or "leftalt" or "rightalt" => "alt",
                "esc" or "escape" => "escape",
                "enter" or "return" or "kenter" => "enter",
                "backspace" => "backspace",
                "capslock" => "capslock",
                "up" or "arrowup" => "up",
                "down" or "arrowdown" => "down",
                "left" or "arrowleft" => "left",
                "right" or "arrowright" => "right",
                "tab" => "tab",
                _ => s,
            };

            return s;
        }

        public override void _Input(InputEvent @event)
        {
            if (string.IsNullOrEmpty(_listeningAction) || @event is not InputEventKey { Pressed: true } keyEvent)
            {
                return;
            }

            CirnoSnowParty.Core.InputBindings.SetBinding(_listeningAction, keyEvent.PhysicalKeycode);
            _listeningAction = null;
            _listeningButton = null;
            _listeningPrev = null;
            BuildKeyRows();
            BuildResetKeyButton();
            GetViewport().SetInputAsHandled();
        }

        /// <summary>0=视频 1=音频 2=键位，其余页面隐藏。</summary>
        private void ShowPanel(int index)
        {
            if (index == 2)
            {
                // 键位页：视频/音频都隐藏，避免音频页被一并显示
                if (_videoPage != null) _videoPage.Visible = false;
                if (_audioPage != null) _audioPage.Visible = false;
            }
            else
            {
                ShowTab(index == 0);
            }

            if (_keyPage == null) return;

            if (index == 2)
            {
                _keyPage.Visible = true;
                _keyPage.Modulate = new Color(1f, 1f, 1f, 0f);
                CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad)
                    .TweenProperty(_keyPage, "modulate:a", 1f, 0.2f);
            }
            else if (_keyPage.Visible)
            {
                _keyPage.Visible = false;
                _keyPage.Modulate = Colors.White;
            }

            // 三个 Tab 的禁用状态统一在这里设定，避免上一个被选中的 Tab 一直不可点
            if (_videoTab != null) _videoTab.Disabled = index == 0;
            if (_audioTab != null) _audioTab.Disabled = index == 1;
            if (_keyTab != null) _keyTab.Disabled = index == 2;
        }

        private void ShowTab(bool video)
        {
            var incoming = video ? _videoPage : _audioPage;
            var outgoing = video ? _audioPage : _videoPage;

            if (_keyPage != null && _keyPage.Visible)
            {
                _keyPage.Visible = false;
                _keyPage.Modulate = Colors.White;
            }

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

            _hoverSound = GD.Load<AudioStream>("res://gameAsset/audios/ui/ui_hover.ogg");
            _pressSound = GD.Load<AudioStream>("res://gameAsset/audios/ui/ui_press.ogg");

            HookPress(_videoTab);
            HookPress(_audioTab);
            HookPress(_keyTab);
            HookPress(_resolution);
            HookPress(_locale);
            HookPress(GetNodeOrNull<Control>("Panel/Content/BackButton"));   // Back 按钮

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
