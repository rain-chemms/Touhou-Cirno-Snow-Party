using Godot;

namespace CirnoSnowParty.UI
{
    /// <summary>拨动开关：只有图标可点击，文字仅作说明，不响应点击。</summary>
    public partial class ToggleSwitch : HBoxContainer
    {
        public event System.Action<bool> Toggled;

        private TextureButton _switch;
        private Label _label;
        private bool _pressed;
        private AudioStreamPlayer _audio;
        private AudioStream _hoverSound;
        private AudioStream _pressSound;
        private AudioStream _onSound;
        private AudioStream _offSound;

        public string Text
        {
            get => _label?.Text ?? string.Empty;
            set { if (_label != null) _label.Text = value; }
        }

        public bool ButtonPressed
        {
            get => _pressed;
            set
            {
                if (_pressed == value && _switch != null)
                {
                    return;
                }

                _pressed = value;
                ApplyState();
            }
        }

        public override void _Ready()
        {
            AddThemeConstantOverride("separation", 12);
            Alignment = BoxContainer.AlignmentMode.Center;   // 内容在本格内居中

            _switch = new TextureButton
            {
                Name = "Switch",
                CustomMinimumSize = new Vector2(72, 36),
                IgnoreTextureSize = true,
                StretchMode = TextureButton.StretchModeEnum.KeepAspectCentered,
                TextureNormal = LoadTexture("checkbutton_off.png"),
                TextureHover = LoadTexture("checkbutton_off_hover.png"),
                TexturePressed = LoadTexture("checkbutton_on_hover.png"),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            };
            _switch.Pressed += () => ButtonPressed = !ButtonPressed;

            _label = new Label
            {
                Name = "Label",
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore,   // 文字不吃点击
            };
            _label.AddThemeFontSizeOverride("font_size", 22);

            AddChild(_switch);
            AddChild(_label);

            _hoverSound = GD.Load<AudioStream>("res://gameAsset/audios/ui/ui_hover.ogg");
            _pressSound = GD.Load<AudioStream>("res://gameAsset/audios/ui/ui_press.ogg");
            _onSound = GD.Load<AudioStream>("res://gameAsset/audios/ui/ui_checkbox_on.ogg");
            _offSound = GD.Load<AudioStream>("res://gameAsset/audios/ui/ui_checkbox_off.ogg");

            _audio = new AudioStreamPlayer { Name = "UiAudio", Bus = "SFX", VolumeDb = -5f };
            AddChild(_audio);

            HookIconFx();
            ApplyState();
        }

        private static Texture2D LoadTexture(string file)
        {
            var path = $"res://gameAsset/textures/ui/selection_controls/{file}";
            return ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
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

        private void ApplyState()
        {
            if (_switch == null)
            {
                return;
            }

            _switch.TextureNormal = _pressed ? LoadTexture("checkbutton_on.png") : LoadTexture("checkbutton_off.png");
            _switch.TextureHover = _pressed ? LoadTexture("checkbutton_on_hover.png") : LoadTexture("checkbutton_off_hover.png");
            _switch.TexturePressed = LoadTexture("checkbutton_on_hover.png");
        }

        /// <summary>只让开关图标做轻微缩放，避免整个控件旋转。</summary>
        private void HookIconFx()
        {
            _switch.Resized += () => _switch.PivotOffset = _switch.Size / 2f;

            void Animate(Vector2 scale, float duration)
            {
                _switch.PivotOffset = _switch.Size / 2f;
                var tween = _switch.CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
                tween.TweenProperty(_switch, "scale", scale, duration);
            }

            _switch.MouseEntered += () =>
            {
                Play(_hoverSound);
                Animate(new Vector2(1.08f, 1.08f), 0.12f);
            };
            _switch.MouseExited += () => Animate(Vector2.One, 0.14f);
            _switch.ButtonDown += () =>
            {
                Play(_pressSound);
                Animate(new Vector2(0.94f, 0.94f), 0.06f);
            };
            _switch.ButtonUp += () =>
            {
                Animate(Vector2.One, 0.14f);
                Play(_pressed ? _onSound : _offSound);   // 开/关各一声
                Toggled?.Invoke(_pressed);
            };
        }
    }
}
