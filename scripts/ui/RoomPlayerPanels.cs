using Godot;

namespace CirnoSnowParty.UI
{
    /// <summary>
    /// 房间等待界面：左右各一张 S 型面板，内部是 16 个透明边框等待位。
    /// 点击空位可以把本地玩家移动到该位置（切换队伍 / 座位），
    /// 玩家所在位置用带名字的按钮填充（复用主菜单 uiButton），移动时按钮滑动过去。
    /// </summary>
    public partial class RoomPlayerPanels : CanvasLayer
    {
        private const int MaxPlayers = 8;
        private const float DefaultSlotWidth = 264f;
        private const float DefaultSlotHeight = 72f;

        // uiButton 贴图自带内边距，放大按钮矩形让它的可见边框正好落在等待框上
        private const float ButtonPadX = 9f;
        private const float ButtonPadY = 6f;
        private const float CurveGap = 58f;

        private float SlotWidth = DefaultSlotWidth;
        private float SlotHeight = DefaultSlotHeight;

        private float _panelWidth;
        private float _panelHeight;
        private Image _curveImage;

        private Control _leftRoot;
        private Control _rightRoot;

        private Button[] _allySlots = new Button[MaxPlayers];
        private Button[] _enemySlots = new Button[MaxPlayers];
        private Vector2[] _allySlotPos = new Vector2[MaxPlayers];
        private Vector2[] _enemySlotPos = new Vector2[MaxPlayers];

        private Button _playerButton;
        private Button _startButton;
        private TextureRect _playerAvatar;
        private Label _playerNameLabel;
        private Label _roomInfoLabel;
        private Label _startHint;
        private Button _roomActionButton;
        private bool _leavingVoluntarily;
        private bool _confirmClosing;
        private Control _profileCard;
        private readonly System.Collections.Generic.Dictionary<int, int> _seatPeers = new();
        private readonly System.Collections.Generic.Dictionary<int, RemoteSeat> _remoteSeats = new();
        private bool _rosterHooked;
        private bool _roomClosedShown;
        private Control _closureOverlay;
        private Panel _closureCard;
        private bool _closureClosing;
        private bool _sidesCollapsed;
        private Vector2 _leftHome;
        private Vector2 _rightHome;
        private Tween _sidesTween;
        private readonly System.Collections.Generic.Dictionary<Button, Vector2> _seatHomes = new();
        private bool _localPlaced;

        private sealed class RemoteSeat
        {
            public Button Button;
            public Label Label;
            public TextureRect Avatar;
            public byte[] AvatarBytes;
            public int Side;
            public int Seat;
        }
        private int _pendingSide = -1;
        private int _pendingSeat = -1;

        private int _playerSide;   // 0 = 我方（右）, 1 = 敌方（左）
        private int _playerSeat;

        /// <summary>点击开始按钮时触发（后续可接联机开局）。</summary>
        public event System.Action StartRequested;

        public override void _Ready()
        {
            Layer = 20;
            BuildWithCurrentViewport();

            var network = CirnoSnowParty.Core.NetworkManager.Instance;
            if (network != null && !_rosterHooked)
            {
                _rosterHooked = true;
                network.RosterChanged += RefreshRoster;
                network.Kicked += OnKicked;
            }
            RefreshRoster();

            if (network != null)
            {
                network.ServerDisconnected += ShowRoomClosed;
            }
        }

        private void BuildWithCurrentViewport()
        {
            foreach (var child in GetChildren())
            {
                RemoveChild(child);
                child.QueueFree();
            }

            Build();
            AnimateIn();
        }

        private void Build()
        {
            var viewport = GetViewport().GetVisibleRect().Size;
            _panelWidth = viewport.X / 3f;
            _panelHeight = viewport.Y;

            var panelTexture = GD.Load<Texture2D>("res://gameAsset/textures/ui/hud/panelCurve.png");
            _curveImage ??= panelTexture.GetImage();

            _leftRoot = CreateSide("EnemySide", panelTexture, viewport, true);
            _rightRoot = CreateSide("AllySide", panelTexture, viewport, false);
            _leftHome = _leftRoot.Position;
            _rightHome = _rightRoot.Position;

            BuildPlayerButton();
            MeasureSlotSize();

            BuildColumn(_leftRoot, "敌方", new Color(0.72f, 0.20f, 0.22f), true, _enemySlots, _enemySlotPos);
            BuildColumn(_rightRoot, "我方", new Color(0.12f, 0.30f, 0.48f), false, _allySlots, _allySlotPos);

            BuildRoomInfo(viewport);
            BuildVersusMark(viewport);
            BuildStartButton(viewport);
            PlacePlayer(false);
        }

        private Control CreateSide(string name, Texture2D texture, Vector2 viewport, bool left)
        {
            var root = new Control
            {
                Name = name,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Position = new Vector2(left ? 0f : viewport.X - _panelWidth, 0f),
                Size = new Vector2(_panelWidth, _panelHeight),
                Modulate = new Color(1f, 1f, 1f, 0f),
            };
            AddChild(root);

            var panel = new NinePatchRect
            {
                Texture = texture,
                PatchMarginLeft = 186,
                PatchMarginRight = 20,
                PatchMarginTop = 24,
                PatchMarginBottom = 24,
                AxisStretchHorizontal = NinePatchRect.AxisStretchMode.Stretch,
                AxisStretchVertical = NinePatchRect.AxisStretchMode.Stretch,
                Modulate = left ? new Color(1f, 0.52f, 0.52f) : new Color(0.92f, 0.98f, 1f),
                Position = Vector2.Zero,
                Size = new Vector2(_panelWidth, _panelHeight),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            root.AddChild(panel);

            if (left)
            {
                panel.Scale = new Vector2(-1f, -1f);
                panel.Position = new Vector2(_panelWidth, _panelHeight);
            }

            return root;
        }

        private void BuildColumn(Control root, string title, Color titleColor, bool left, Button[] slots, Vector2[] positions)
        {
            var textLeft = left ? 26f : _panelWidth * 0.40f;
            var textWidth = left ? _panelWidth * 0.42f : _panelWidth - textLeft - 26f;

            var titleY = left ? _panelHeight - 108f : 56f;
            var lineY = left ? _panelHeight - 140f : 122f;
            var rowStep = (_panelHeight - 240f) / MaxPlayers;

            var titleLabel = new Label
            {
                Text = title,
                Position = new Vector2(textLeft, titleY),
                Size = new Vector2(textWidth, 52f),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            titleLabel.AddThemeFontSizeOverride("font_size", 34);
            titleLabel.AddThemeColorOverride("font_color", titleColor);
            titleLabel.AddThemeColorOverride("font_shadow_color", new Color(1f, 1f, 1f, 0.55f));
            titleLabel.AddThemeConstantOverride("shadow_offset_x", 2);
            titleLabel.AddThemeConstantOverride("shadow_offset_y", 2);
            root.AddChild(titleLabel);

            var separator = new ColorRect
            {
                Color = new Color(titleColor.R, titleColor.G, titleColor.B, 0.45f),
                Position = new Vector2(textLeft + 24f, lineY),
                Size = new Vector2(textWidth - 48f, 2f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            root.AddChild(separator);

            for (var i = 0; i < MaxPlayers; i++)
            {
                var rowY = left ? _panelHeight - 252f - i * rowStep : 164f + i * rowStep;
                var yNorm = Mathf.Clamp(rowY / _panelHeight, 0f, 1f);
                var curveX = CurveBoundaryAt(yNorm, left);

                // 与 S 曲线保持距离，并限制在面板内，避免超出曲线
                var rowX = left
                    ? Mathf.Max(18f, curveX - SlotWidth - CurveGap)
                    : Mathf.Min(_panelWidth - SlotWidth - 18f, curveX + CurveGap);

                var slot = CreateSlotButton(left, left ? new Color(0.78f, 0.30f, 0.32f) : new Color(0.30f, 0.52f, 0.78f));
                slot.Text = string.Empty;
                slot.Position = new Vector2(rowX, rowY);

                // 编号放在等待框外侧
                var numberLabel = new Label
                {
                    Text = (i + 1).ToString(),
                    Size = new Vector2(30f, SlotHeight),
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                numberLabel.AddThemeFontSizeOverride("font_size", 24);
                numberLabel.AddThemeColorOverride("font_color", new Color(1f, 1f, 1f, 0.95f));
                numberLabel.AddThemeColorOverride("font_outline_color", new Color(0.15f, 0.2f, 0.28f, 0.55f));
                numberLabel.AddThemeConstantOverride("outline_size", 4);

                // 编号放在远离 S 曲线的一侧
                var numberX = left ? rowX - 34f : rowX + SlotWidth + 4f;
                numberX = Mathf.Clamp(numberX, 4f, _panelWidth - 34f);
                numberLabel.Position = new Vector2(numberX, rowY);

                root.AddChild(numberLabel);

                // 复制索引，避免 for 循环捕获导致的越界
                var seatIndex = i;
                var isEnemySide = left;
                slot.Pressed += () => OnSlotPressed(isEnemySide, seatIndex);
                root.AddChild(slot);

                slots[i] = slot;

                // 记录到 CanvasLayer 坐标系，供玩家按钮滑动使用
                var originX = left ? 0f : GetViewport().GetVisibleRect().Size.X - _panelWidth;
                positions[i] = slot.Position + new Vector2(originX, 0f);
            }
        }

        private Button CreateSlotButton(bool enemy, Color borderColor)
        {
            var button = new CirnoSnowParty.UI.UiButtonFx
            {
                Text = string.Empty,
                MouseFilter = Control.MouseFilterEnum.Stop,
                Size = new Vector2(SlotWidth, SlotHeight),
                HoverScale = 1.06f,
                HoverTiltDegrees = 1.5f,
            };

            ApplySlotStyle(button, borderColor, false);
            button.AddThemeFontSizeOverride("font_size", 22);
            button.AddThemeColorOverride("font_color", new Color(1f, 1f, 1f, 0.92f));
            button.AddThemeColorOverride("font_outline_color", new Color(0.15f, 0.2f, 0.28f, 0.6f));
            button.AddThemeConstantOverride("outline_size", 4);

            return button;
        }

        private static void ApplySlotStyle(Button button, Color borderColor, bool filled)
        {
            var style = new StyleBoxFlat
            {
                BgColor = filled ? new Color(0.97f, 0.99f, 1f, 0.95f) : new Color(1f, 1f, 1f, 0.08f),
                BorderColor = borderColor,
                BorderWidthLeft = 4,
                BorderWidthTop = 4,
                BorderWidthRight = 4,
                BorderWidthBottom = 4,
                CornerRadiusTopLeft = 14,
                CornerRadiusTopRight = 14,
                CornerRadiusBottomLeft = 14,
                CornerRadiusBottomRight = 14,
                ContentMarginLeft = 14f,
                ContentMarginRight = 14f,
            };

            var hover = (StyleBoxFlat)style.Duplicate();
            hover.BgColor = filled
                ? new Color(1f, 1f, 1f, 1f)
                : new Color(1f, 1f, 1f, 0.18f);

            button.AddThemeStyleboxOverride("normal", style);
            button.AddThemeStyleboxOverride("hover", hover);
            button.AddThemeStyleboxOverride("pressed", hover);
            button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        }

        private void BuildPlayerButton()
        {
            var scene = GD.Load<PackedScene>("res://scenes/ui/common/uiButton.tscn");
            _playerButton = scene.Instantiate<Button>();
            _playerButton.Name = "LocalPlayerSeat";
            _playerButton.Text = string.Empty;
            _playerButton.Size = new Vector2(SlotWidth + ButtonPadX * 2f, SlotHeight + ButtonPadY * 2f);
            _playerButton.CustomMinimumSize = new Vector2(SlotWidth, SlotHeight);
            AddSeatMarkers(_playerButton);
            _playerButton.GuiInput += e =>
            {
                if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
                {
                    (_playerButton as CirnoSnowParty.UI.UiButtonFx)?.PlayPressFeedback();
                    OpenProfileCard(CirnoSnowParty.Core.NetworkManager.Instance?.LocalId ?? 1);
                }
            };

            _playerButton.Visible = false;
            AddChild(_playerButton);

            // 左侧圆形头像
            _playerAvatar = new TextureRect
            {
                Position = new Vector2(8f, (SlotHeight - 44f) * 0.5f),
                Size = new Vector2(44f, 44f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Visible = false,
            };

            var avatarShader = GD.Load<Shader>("res://gameAsset/shaders/avatarCircle.gdshader");
            if (avatarShader != null)
            {
                var material = new ShaderMaterial { Shader = avatarShader };
                material.SetShaderParameter("ring_width", 0.08f);
                _playerAvatar.Material = material;
            }

            _playerButton.AddChild(_playerAvatar);

            // 头像右侧的名字
            _playerNameLabel = new Label
            {
                Text = CirnoSnowParty.Core.GameState.Instance?.PlayerName ?? "无名妖怪",
                Position = new Vector2(8f, 0f),
                Size = new Vector2(SlotWidth - 16f, SlotHeight),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _playerNameLabel.AddThemeFontSizeOverride("font_size", 22);
            _playerNameLabel.AddThemeColorOverride("font_color", new Color(0.12f, 0.28f, 0.46f));
            _playerButton.AddChild(_playerNameLabel);

            RefreshPlayerAvatar();
        }

        /// <summary>用玩家按钮的真实最小尺寸确定等待框尺寸，保证框正好包住按钮。</summary>
        private void MeasureSlotSize()
        {
            if (_playerButton == null)
            {
                return;
            }

            _playerButton.Size = Vector2.Zero;
            var minimum = _playerButton.GetCombinedMinimumSize();
            SlotWidth = Mathf.Max(DefaultSlotWidth, minimum.X);
            SlotHeight = Mathf.Max(DefaultSlotHeight, minimum.Y);
            _playerButton.Size = new Vector2(SlotWidth, SlotHeight);
        }

        private static void ResetColumn(Button[] slots, bool enemySide)
        {
            var border = enemySide ? new Color(0.78f, 0.30f, 0.32f) : new Color(0.30f, 0.52f, 0.78f);

            for (var i = 0; i < slots.Length; i++)
            {
                if (slots[i] == null)
                {
                    continue;
                }

                slots[i].Text = string.Empty;
                slots[i].Modulate = Colors.White;
                ApplySlotStyle(slots[i], border, false);
            }
        }

        /// <summary>读取头像路径并显示在座位按钮左侧。</summary>
        private void RefreshPlayerAvatar()
        {
            if (_playerAvatar == null || _playerNameLabel == null)
            {
                return;
            }

            var path = CirnoSnowParty.Core.GameState.Instance?.AvatarPath;
            Texture2D texture = null;

            if (!string.IsNullOrEmpty(path))
            {
                var image = new Image();
                if (image.Load(path) == Error.Ok)
                {
                    var side = Mathf.Min(image.GetWidth(), image.GetHeight());
                    var offset = new Vector2I((image.GetWidth() - side) / 2, (image.GetHeight() - side) / 2);
                    var square = image.GetRegion(new Rect2I(offset, new Vector2I(side, side)));
                    texture = ImageTexture.CreateFromImage(square);
                }
            }

            const float avatarSize = 44f;

            // 头像在自己那一半（左半）内水平居中，并在可视区域内垂直居中
            var avatarX = ButtonPadX + (SlotWidth * 0.5f - avatarSize) * 0.5f;
            var avatarY = ButtonPadY + (SlotHeight - avatarSize) * 0.5f;

            if (texture != null)
            {
                _playerAvatar.Texture = texture;
                _playerAvatar.Visible = true;
                _playerAvatar.Position = new Vector2(avatarX, avatarY);

                // 名字在“头像右侧到按钮右缘”的区域内居中，不贴边
                // 文字区域整体左移：与头像轻微贴近，右侧留同样边距
                var textLeft = avatarX + avatarSize - 12f;
                var textRight = ButtonPadX + SlotWidth - 10f;
                _playerNameLabel.Position = new Vector2(textLeft, ButtonPadY);
                _playerNameLabel.Size = new Vector2(Mathf.Max(10f, textRight - textLeft), SlotHeight);
                _playerNameLabel.HorizontalAlignment = HorizontalAlignment.Center;
            }
            else
            {
                _playerAvatar.Visible = false;
                _playerNameLabel.Position = new Vector2(ButtonPadX, ButtonPadY);
                _playerNameLabel.Size = new Vector2(SlotWidth, SlotHeight);
                _playerNameLabel.HorizontalAlignment = HorizontalAlignment.Center;
            }
        }

        private void OnSlotPressed(bool enemy, int index)
        {
            var side = enemy ? 1 : 0;
            if (side == _playerSide && index == _playerSeat)
            {
                return;
            }

            _playerSide = side;
            _playerSeat = index;

            if (CirnoSnowParty.Core.GameState.Instance != null)
            {
                CirnoSnowParty.Core.GameState.Instance.TeamSide = side;
                CirnoSnowParty.Core.GameState.Instance.TeamSeat = index;
            }

            // 同步给房主，再广播给所有人
            _pendingSide = side;
            _pendingSeat = index;
            CirnoSnowParty.Core.NetworkManager.Instance?.RequestSeat(side, index);

            // 若此时房主还没登记到我们，0.8 秒后重试一次
            GetTree().CreateTimer(0.8).Timeout += RetryPendingSeat;

            PlacePlayer(true);
        }


        private void RetryPendingSeat()
        {
            if (_pendingSide < 0)
            {
                return;
            }

            var network = CirnoSnowParty.Core.NetworkManager.Instance;
            if (network == null || !network.IsOnline)
            {
                return;
            }

            if (network.Players.TryGetValue(network.LocalId, out var mine)
                && mine.Side == _pendingSide && mine.Seat == _pendingSeat)
            {
                _pendingSide = -1;
                _pendingSeat = -1;
                return;
            }

            network.RequestSeat(_pendingSide, _pendingSeat);
        }

        /// <summary>把本地玩家按钮放到当前选择的等待位（可选择带动画）。</summary>
        private void PlacePlayer(bool animate)
        {
            if (_playerButton == null)
            {
                return;
            }

            var slots = _playerSide == 0 ? _allySlots : _enemySlots;
            var positions = _playerSide == 0 ? _allySlotPos : _enemySlotPos;

            // 先恢复两侧所有格子，避免换边后旧位置的框仍然隐藏
            ResetColumn(_allySlots, false);
            ResetColumn(_enemySlots, true);

            var target = positions[_playerSeat] - new Vector2(ButtonPadX, ButtonPadY);
            _seatHomes[_playerButton] = target;
            _playerButton.Visible = true;
            _playerButton.Size = new Vector2(SlotWidth + ButtonPadX * 2f, SlotHeight + ButtonPadY * 2f);

            if (animate && _playerButton.IsInsideTree())
            {
                _playerButton.PivotOffset = new Vector2(SlotWidth * 0.5f, SlotHeight * 0.5f);
                var tween = CreateTween().SetParallel();
                tween.TweenProperty(_playerButton, "position", target, 0.3f)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                tween.TweenProperty(_playerButton, "scale", Vector2.One, 0.3f)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            }
            else
            {
                _playerButton.Position = target;
            }

            // 玩家占用的格子隐藏边框，避免与按钮描边错位（仍保留点击区域）
            if (slots[_playerSeat] != null)
            {
                slots[_playerSeat].Text = string.Empty;
                slots[_playerSeat].Modulate = new Color(1f, 1f, 1f, 0f);
            }
        }

        /// <summary>屏幕中央的 VS 标志：V 红色、S 蓝色，两个字母靠拢排布。</summary>
        public override void _UnhandledInput(InputEvent @event)
        {
            if (@event is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
            {
                return;
            }

            if (_roomClosedShown)
            {
                return;
            }

            if (_profileCard != null && IsInstanceValid(_profileCard))
            {
                return;
            }

            var mouse = GetViewport().GetMousePosition();

            foreach (var pair in _seatPeers)
            {
                var side = pair.Key / 10;
                var seat = pair.Key % 10;
                var slot = side == 1 ? _enemySlots[seat] : _allySlots[seat];
                if (slot == null)
                {
                    continue;
                }

                var rect = new Rect2(slot.GlobalPosition, slot.Size);
                if (!rect.HasPoint(mouse))
                {
                    continue;
                }

                var target = pair.Value == CirnoSnowParty.Core.NetworkManager.Instance?.LocalId
                    ? _playerButton
                    : _remoteSeats.TryGetValue(pair.Value, out var view) ? view.Button : null;

                (target as CirnoSnowParty.UI.UiButtonFx)?.PlayPressFeedback();
                OpenProfileCard(pair.Value);
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        public override void _ExitTree()
        {
            var network = CirnoSnowParty.Core.NetworkManager.Instance;
            if (network != null && _rosterHooked)
            {
                network.RosterChanged -= RefreshRoster;
                network.Kicked -= OnKicked;
                network.ServerDisconnected -= ShowRoomClosed;
                _rosterHooked = false;
            }
        }

        /// <summary>房间信息：房主 IP 与端口。</summary>
        /// <summary>复用主界面按钮预制体（含 UiButtonFx 动画与音效）。</summary>
        private static Button CreatePrefabButton(string text, Vector2 position, Vector2 size, Color? tint = null)
        {
            var scene = GD.Load<PackedScene>("res://scenes/ui/common/uiButton.tscn");
            var button = scene.Instantiate<Button>();
            button.Text = text;
            button.Position = position;
            button.Size = size;
            button.CustomMinimumSize = size;
            button.AddThemeFontSizeOverride("font_size", 22);

            if (tint.HasValue)
            {
                button.Modulate = tint.Value;
            }

            return button;
        }

        /// <summary>收起 / 展开左右两侧的玩家列表（等待时准备状态切换）。</summary>
        private void SetSidesCollapsed(bool collapsed, bool animate)
        {
            if (_leftRoot == null || _rightRoot == null)
            {
                return;
            }

            if (_sidesCollapsed == collapsed && animate)
            {
                return;
            }

            _sidesCollapsed = collapsed;
            _sidesTween?.Kill();

            var leftTarget = _leftHome + new Vector2(collapsed ? -_panelWidth - 40f : 0f, 0f);
            var rightTarget = _rightHome + new Vector2(collapsed ? _panelWidth + 40f : 0f, 0f);

            // 座位按钮是 CanvasLayer 的直接子节点，需要按所在阵营跟随面板一起移动
            var seatButtons = new System.Collections.Generic.List<(Button Button, int Side, Vector2 Home)>();

            if (_playerButton != null)
            {
                var home = _seatHomes.TryGetValue(_playerButton, out var h) ? h : _playerButton.Position;
                seatButtons.Add((_playerButton, _playerSide, home));
            }

            foreach (var view in _remoteSeats.Values)
            {
                if (!IsInstanceValid(view.Button))
                {
                    continue;
                }

                var home = _seatHomes.TryGetValue(view.Button, out var h) ? h : view.Button.Position;
                seatButtons.Add((view.Button, view.Side, home));
            }

            Vector2 Shift(int side) => new(collapsed ? (side == 1 ? -_panelWidth - 40f : _panelWidth + 40f) : 0f, 0f);

            if (!animate)
            {
                _leftRoot.Position = leftTarget;
                _rightRoot.Position = rightTarget;
                _leftRoot.Visible = !collapsed;
                _rightRoot.Visible = !collapsed;

                foreach (var (button, side, home) in seatButtons)
                {
                    button.Position = home + Shift(side);
                    button.Visible = !collapsed;
                }

                return;
            }

            _leftRoot.Visible = true;
            _rightRoot.Visible = true;

            _sidesTween = CreateTween().SetParallel(true)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
            _sidesTween.TweenProperty(_leftRoot, "position", leftTarget, 0.35f);
            _sidesTween.TweenProperty(_rightRoot, "position", rightTarget, 0.35f);
            _sidesTween.TweenProperty(_leftRoot, "modulate:a", collapsed ? 0f : 1f, 0.3f);
            _sidesTween.TweenProperty(_rightRoot, "modulate:a", collapsed ? 0f : 1f, 0.3f);

            foreach (var (button, side, home) in seatButtons)
            {
                button.Visible = true;

                if (!collapsed)
                {
                    // 展开时从屏幕外滑回原位
                    var offscreen = new Vector2(side == 1 ? -_panelWidth - 40f : _panelWidth + 40f, 0f);
                    button.Position = home + offscreen;
                    button.Modulate = new Color(1f, 1f, 1f, 0f);
                }

                _sidesTween.TweenProperty(button, "position", home + Shift(side), 0.35f);
                _sidesTween.TweenProperty(button, "modulate:a", collapsed ? 0f : 1f, 0.3f);
            }

            _sidesTween.Chain().TweenCallback(Callable.From(() =>
            {
                if (!collapsed)
                {
                    return;
                }

                if (IsInstanceValid(_leftRoot) && IsInstanceValid(_rightRoot))
                {
                    _leftRoot.Visible = false;
                    _rightRoot.Visible = false;
                }

                foreach (var (button, _, home) in seatButtons)
                {
                    if (IsInstanceValid(button))
                    {
                        button.Visible = false;
                    }
                }
            }));
        }

        /// <summary>房主退出后：遮罩提示并返回主菜单。</summary>
        private void ShowRoomClosed()
        {
            if (_leavingVoluntarily)
            {
                return;
            }

            ShowClosure("房主已离开", "房间已关闭，即将返回主菜单", 5.0);
        }

        private void OnKicked(string reason)
        {
            ShowClosure("已被移出房间", string.IsNullOrEmpty(reason) ? "房主将你移出了房间" : reason, 4.0);
        }

        private void ShowClosure(string titleText, string subtitleText, double autoSeconds)
        {
            if (_roomClosedShown)
            {
                return;
            }

            _roomClosedShown = true;

            var overlay = new Control
            {
                Name = "RoomClosed",
                MouseFilter = Control.MouseFilterEnum.Stop,
                ProcessMode = ProcessModeEnum.Always,
            };
            AddChild(overlay);
            var viewport = GetViewport().GetVisibleRect().Size;
            overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

            var dim = new ColorRect { Color = new Color(0.05f, 0.10f, 0.18f, 0.62f) };
            overlay.AddChild(dim);
            dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

            var panel = new Panel
            {
                Position = new Vector2((viewport.X - 520f) * 0.5f, (viewport.Y - 260f) * 0.5f),
                Size = new Vector2(520f, 260f),
            };
            panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.93f, 0.96f, 1f, 0.98f),
                BorderColor = new Color(0.72f, 0.42f, 0.42f),
                BorderWidthLeft = 3,
                BorderWidthTop = 3,
                BorderWidthRight = 3,
                BorderWidthBottom = 3,
                CornerRadiusTopLeft = 20,
                CornerRadiusTopRight = 20,
                CornerRadiusBottomLeft = 20,
                CornerRadiusBottomRight = 20,
            });
            overlay.AddChild(panel);
            _closureOverlay = overlay;
            _closureCard = panel;

            overlay.Modulate = new Color(1f, 1f, 1f, 0f);
            panel.PivotOffset = panel.Size * 0.5f;
            panel.Scale = new Vector2(0.92f, 0.92f);

            var enter = CreateTween().SetParallel(true)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            enter.TweenProperty(overlay, "modulate:a", 1f, 0.18f);
            enter.TweenProperty(panel, "scale", Vector2.One, 0.24f)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);

            var title = new Label
            {
                Text = titleText,
                Position = new Vector2(0f, 40f),
                Size = new Vector2(520f, 48f),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            title.AddThemeFontSizeOverride("font_size", 32);
            title.AddThemeColorOverride("font_color", new Color(0.55f, 0.18f, 0.20f));
            panel.AddChild(title);

            var subtitle = new Label
            {
                Text = subtitleText,
                Position = new Vector2(0f, 104f),
                Size = new Vector2(520f, 60f),
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            subtitle.AddThemeFontSizeOverride("font_size", 20);
            subtitle.AddThemeColorOverride("font_color", new Color(0.32f, 0.40f, 0.50f));
            panel.AddChild(subtitle);

            var back = CreatePrefabButton("返回主菜单",
                new Vector2((520f - 200f) * 0.5f, 178f), new Vector2(200f, 52f),
                new Color(1f, 0.55f, 0.55f));
            back.Pressed += ReturnToMenuAfterClose;
            panel.AddChild(back);

            GetTree().CreateTimer(autoSeconds).Timeout += ReturnToMenuAfterClose;
        }

        /// <summary>右键座位：名片样式玩家资料卡（淡入淡出）。</summary>
        private void OpenProfileCard(int peerId)
        {
            var network = CirnoSnowParty.Core.NetworkManager.Instance;
            CirnoSnowParty.Core.NetworkManager.PlayerInfo info = null;

            if (network != null)
            {
                network.Players.TryGetValue(peerId, out info);
            }

            if (info == null)
            {
                var state = CirnoSnowParty.Core.GameState.Instance;
                info = new CirnoSnowParty.Core.NetworkManager.PlayerInfo
                {
                    Name = state?.PlayerName ?? "无名妖怪",
                    Ability = state?.Ability ?? string.Empty,
                    Race = state?.Race ?? string.Empty,
                    Avatar = CirnoSnowParty.Core.NetworkManager.BuildAvatarPng(state?.AvatarPath),
                };
            }

            if (_profileCard != null && IsInstanceValid(_profileCard))
            {
                _profileCard.QueueFree();
            }

            var viewport = GetViewport().GetVisibleRect().Size;
            var overlay = new Control
            {
                Name = "ProfileCard",
                MouseFilter = Control.MouseFilterEnum.Stop,
                ProcessMode = ProcessModeEnum.Always,
            };
            _profileCard = overlay;
            AddChild(overlay);
            overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            overlay.Modulate = new Color(1f, 1f, 1f, 0f);

            var dim = new ColorRect { Color = new Color(0.05f, 0.10f, 0.18f, 0.45f) };
            overlay.AddChild(dim);
            dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            dim.GuiInput += e =>
            {
                if (e is InputEventMouseButton { Pressed: true })
                {
                    CloseProfileCard(overlay);
                }
            };

            var card = new Panel
            {
                Position = new Vector2((viewport.X - 720f) * 0.5f, (viewport.Y - 380f) * 0.5f),
                Size = new Vector2(720f, 380f),
            };
            card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.93f, 0.95f, 0.98f, 0.98f),
                BorderColor = new Color(0.55f, 0.65f, 0.78f, 0.95f),
                BorderWidthLeft = 3,
                BorderWidthTop = 3,
                BorderWidthRight = 3,
                BorderWidthBottom = 3,
                CornerRadiusTopLeft = 18,
                CornerRadiusTopRight = 18,
                CornerRadiusBottomLeft = 18,
                CornerRadiusBottomRight = 18,
            });
            card.MouseFilter = Control.MouseFilterEnum.Ignore;
            overlay.AddChild(card);

            var avatar = new TextureRect
            {
                Position = new Vector2(32f, 32f),
                Size = new Vector2(124f, 124f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            var shader = GD.Load<Shader>("res://gameAsset/shaders/avatarCircle.gdshader");
            if (shader != null)
            {
                avatar.Material = new ShaderMaterial { Shader = shader };
            }

            var texture = AvatarTexture(info.Avatar);
            avatar.Texture = texture;
            card.AddChild(avatar);

            Label Text(string text, int size, Color color, Vector2 pos, Vector2 size2)
            {
                var label = new Label
                {
                    Text = text,
                    Position = pos,
                    Size = size2,
                    VerticalAlignment = VerticalAlignment.Center,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                label.AddThemeFontSizeOverride("font_size", size);
                label.AddThemeColorOverride("font_color", color);
                card.AddChild(label);
                return label;
            }

            var isHostPeer = peerId == 1;
            Text(info.Name, 36, new Color(0.14f, 0.26f, 0.40f), new Vector2(190f, 40f), new Vector2(360f, 48f));
            Text("能力", 20, new Color(0.40f, 0.47f, 0.56f), new Vector2(200f, 140f), new Vector2(70f, 32f));
            Text(info.Ability, 20, new Color(0.18f, 0.28f, 0.40f), new Vector2(284f, 140f), new Vector2(380f, 32f));
            Text("种族", 20, new Color(0.40f, 0.47f, 0.56f), new Vector2(200f, 210f), new Vector2(70f, 32f));
            Text(info.Race, 20, new Color(0.18f, 0.28f, 0.40f), new Vector2(284f, 210f), new Vector2(380f, 32f));

            var sideText = info.Side == 1 ? "敌方" : "我方";
            Text($"位置   {sideText} {info.Seat + 1} 号位", 20, new Color(0.30f, 0.38f, 0.48f), new Vector2(200f, 280f), new Vector2(460f, 32f));

            if (isHostPeer)
            {
                Text("★ 房主", 22, new Color(0.85f, 0.62f, 0.10f), new Vector2(540f, 44f), new Vector2(150f, 34f));
            }
            else if (info.Ready)
            {
                Text("✔ 已准备", 20, new Color(0.16f, 0.62f, 0.32f), new Vector2(536f, 44f), new Vector2(150f, 34f));
            }

            if (network != null && network.IsHost && peerId != 1)
            {
                var kick = CreatePrefabButton("踢出房间",
                    new Vector2(492f, 294f), new Vector2(168f, 52f),
                    new Color(1f, 0.55f, 0.55f));
                kick.Pressed += () =>
                {
                    network.Kick(peerId);
                    CloseProfileCard(overlay);
                };
                card.AddChild(kick);
            }

            var tween = CreateTween();
            tween.TweenProperty(overlay, "modulate:a", 1f, 0.16f);
        }

        private void CloseProfileCard(Control overlay)
        {
            if (!IsInstanceValid(overlay))
            {
                return;
            }

            // 立即取消输入拦截，避免淡出过程中/暂停时挡住所有按钮
            overlay.MouseFilter = Control.MouseFilterEnum.Ignore;

            var tween = CreateTween().SetPauseMode(Tween.TweenPauseMode.Process);
            tween.TweenProperty(overlay, "modulate:a", 0f, 0.14f);
            tween.TweenCallback(Callable.From(() =>
            {
                if (IsInstanceValid(overlay))
                {
                    overlay.QueueFree();
                }
            }));

            // 兜底：无论动画是否运行都保证释放
            GetTree().CreateTimer(0.4, processAlways: true).Timeout += () =>
            {
                if (IsInstanceValid(overlay))
                {
                    overlay.QueueFree();
                }
            };
        }

        private void ReturnToMenuAfterClose()
        {
            if (_closureClosing)
            {
                return;
            }

            _closureClosing = true;

            if (IsInstanceValid(_closureOverlay))
            {
                _closureOverlay.MouseFilter = Control.MouseFilterEnum.Ignore;

                var exit = CreateTween().SetParallel(true)
                    .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
                exit.TweenProperty(_closureOverlay, "modulate:a", 0f, 0.16f);

                if (IsInstanceValid(_closureCard))
                {
                    exit.TweenProperty(_closureCard, "scale", new Vector2(0.94f, 0.94f), 0.16f);
                }

                exit.Chain().TweenCallback(Callable.From(TransitionToMainMenu));
            }
            else
            {
                TransitionToMainMenu();
            }
        }

        private void TransitionToMainMenu()
        {
            var transition = CirnoSnowParty.Core.SceneTransition.Instance;
            if (transition != null)
            {
                transition.Play("res://scenes/ui/screens/mainMenu.tscn", cameraMove: false);
            }
            else
            {
                GetTree().ChangeSceneToFile("res://scenes/ui/screens/mainMenu.tscn");
            }
        }

        private void BuildRoomInfo(Vector2 viewport)
        {
            var network = CirnoSnowParty.Core.NetworkManager.Instance;
            var text = network != null && network.IsOnline
                ? $"房间  {network.RoomIp}:{network.RoomPort}"
                : "单机房间";

            _roomInfoLabel = new Label
            {
                Text = text,
                Position = new Vector2(0f, 18f),
                Size = new Vector2(viewport.X, 34f),
                HorizontalAlignment = HorizontalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _roomInfoLabel.AddThemeFontSizeOverride("font_size", 22);
            _roomInfoLabel.AddThemeColorOverride("font_color", new Color(0.90f, 0.96f, 1f));
            _roomInfoLabel.AddThemeColorOverride("font_outline_color", new Color(0.20f, 0.30f, 0.44f, 0.85f));
            _roomInfoLabel.AddThemeConstantOverride("outline_size", 6);
            AddChild(_roomInfoLabel);
        }

        /// <summary>按 NetworkManager 名单刷新席位：本地玩家保持可选位置，其他玩家放进空位。</summary>
        private void RefreshRoster()
        {
            // 先恢复所有空框，再按名单隐藏被占用的席位
            ResetColumn(_allySlots, false);
            ResetColumn(_enemySlots, true);

            var network = CirnoSnowParty.Core.NetworkManager.Instance;
            if (network == null || !network.IsOnline)
            {
                return;
            }

            var localId = network.LocalId;
            _seatPeers.Clear();
            var seen = new System.Collections.Generic.HashSet<int>();
            var used = new System.Collections.Generic.HashSet<(int Side, int Seat)>();

            foreach (var pair in network.Players)
            {
                var info = pair.Value;
                var side = info.Side == 1 ? 1 : 0;
                var seat = Mathf.Clamp(info.Seat, 0, MaxPlayers - 1);

                if (pair.Key == localId)
                {
                    var slotPositions = side == 1 ? _enemySlotPos : _allySlotPos;
                    var wanted = slotPositions[seat];
                    var atTarget = _playerButton != null
                        && _playerButton.Position.DistanceTo(wanted) < 1f;

                    var changed = !_localPlaced || _playerSide != side || _playerSeat != seat || !atTarget;
                    var wasPlaced = _localPlaced;

                    _playerSide = side;
                    _playerSeat = seat;
                    _localPlaced = true;

                    _playerNameLabel.Text = info.Name;
                    RefreshPlayerAvatarFromBytes(info.Avatar);
                    SetSeatMarkers(_playerButton, pair.Key == 1, info.Ready);

                    // 首次落位不播动画；之后任何位置变化都从当前位置滑过去
                    PlacePlayer(wasPlaced && changed);
                    if (_sidesCollapsed)
                    {
                        _playerButton.Modulate = new Color(1f, 1f, 1f, 0f);
                        _playerButton.Visible = false;
                    }
                    used.Add((side, seat));
                    _seatPeers[side * 10 + seat] = pair.Key;
                    continue;
                }

                seen.Add(pair.Key);
                if (_remoteSeats.TryGetValue(pair.Key, out var view) && IsInstanceValid(view.Button))
                {
                    UpdateRemoteSeat(pair.Key, view, info, side, seat);
                }
                else
                {
                    CreateRemoteSeat(pair.Key, info, side, seat);
                }

                used.Add((side, seat));
            }

            // 离开的玩家：淡出后释放
            var stale = new System.Collections.Generic.List<int>();
            foreach (var pair in _remoteSeats)
            {
                if (!seen.Contains(pair.Key))
                {
                    stale.Add(pair.Key);
                }
            }

            foreach (var id in stale)
            {
                var view = _remoteSeats[id];
                _remoteSeats.Remove(id);

                if (!IsInstanceValid(view.Button))
                {
                    continue;
                }

                var button = view.Button;
                var tween = CreateTween();
                tween.TweenProperty(button, "modulate:a", 0f, 0.18f);
                tween.TweenCallback(Callable.From(() =>
                {
                    if (IsInstanceValid(button))
                    {
                        button.QueueFree();
                    }
                }));
            }

            // 非房主准备后收起两侧面板，取消准备再弹出
            var localReady = network.Players.TryGetValue(localId, out var localInfo) && localInfo.Ready;
            SetSidesCollapsed(!network.IsHost && localReady, true);

            // 房主：关闭房间；客机：退出房间
            if (_roomActionButton != null)
            {
                _roomActionButton.Visible = true;
                _roomActionButton.Text = network.IsHost ? "关闭房间" : "退出房间";
            }

            // 开始/准备按钮文案
            if (_startButton != null)
            {
                _startButton.Disabled = false;
                if (network.IsHost)
                {
                    _startButton.Text = "开始游戏";
                }
                else
                {
                    var ready = network.Players.TryGetValue(network.LocalId, out var mine) && mine.Ready;
                    _startButton.Text = ready ? "取消准备" : "准备";
                }
            }

            // 隐藏所有被占用的空框（本地玩家的框由 PlacePlayer 隐藏）
            for (var i = 0; i < MaxPlayers; i++)
            {
                if (_allySlots[i] != null && used.Contains((0, i)))
                {
                    _allySlots[i].Modulate = new Color(1f, 1f, 1f, 0f);
                }

                if (_enemySlots[i] != null && used.Contains((1, i)))
                {
                    _enemySlots[i].Modulate = new Color(1f, 1f, 1f, 0f);
                }
            }

        }

        private void CreateRemoteSeat(int peerId, CirnoSnowParty.Core.NetworkManager.PlayerInfo info, int side, int seat)
        {
            var scene = GD.Load<PackedScene>("res://scenes/ui/common/uiButton.tscn");
            var button = scene.Instantiate<Button>();
            button.Name = $"Remote{peerId}";
            button.Text = string.Empty;
            button.Size = new Vector2(SlotWidth + ButtonPadX * 2f, SlotHeight + ButtonPadY * 2f);
            button.CustomMinimumSize = new Vector2(SlotWidth, SlotHeight);
            button.Position = SlotPosition(side, seat);
            _seatHomes[button] = button.Position;
            button.MouseFilter = Control.MouseFilterEnum.Stop;
            button.Modulate = new Color(1f, 1f, 1f, 0f);
            AddChild(button);

            var avatar = new TextureRect
            {
                Position = new Vector2(ButtonPadX + (SlotWidth * 0.5f - 44f) * 0.5f,
                    ButtonPadY + (SlotHeight - 44f) * 0.5f),
                Size = new Vector2(44f, 44f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };

            var shader = GD.Load<Shader>("res://gameAsset/shaders/avatarCircle.gdshader");
            if (shader != null)
            {
                var material = new ShaderMaterial { Shader = shader };
                material.SetShaderParameter("ring_width", 0.08f);
                avatar.Material = material;
            }

            button.AddChild(avatar);

            var label = new Label
            {
                Text = info.Name,
                Position = new Vector2(ButtonPadX, ButtonPadY),
                Size = new Vector2(SlotWidth, SlotHeight),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            label.AddThemeFontSizeOverride("font_size", 22);
            label.AddThemeColorOverride("font_color", new Color(0.12f, 0.28f, 0.46f));
            button.AddChild(label);
            AddSeatMarkers(button);
            button.GuiInput += e =>
            {
                if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
                {
                    (button as CirnoSnowParty.UI.UiButtonFx)?.PlayPressFeedback();
                    OpenProfileCard(peerId);
                }
            };

            var view = new RemoteSeat
            {
                Button = button,
                Label = label,
                Avatar = avatar,
                Side = side,
                Seat = seat,
            };

            _remoteSeats[peerId] = view;
            ApplyRemoteVisual(view, info, peerId, side, seat);

            if (_sidesCollapsed)
            {
                button.Modulate = new Color(1f, 1f, 1f, 0f);
                button.Visible = false;
            }

            // 左键点击远端玩家按钮 = 请求移动到该位置（同队交换 / 跨队互换）
            button.Pressed += () => OnSlotPressed(view.Side == 1, view.Seat);

            // 入场淡入
            var fade = CreateTween();
            fade.TweenProperty(button, "modulate:a", 1f, 0.2f);
        }

        private void UpdateRemoteSeat(int peerId, RemoteSeat view, CirnoSnowParty.Core.NetworkManager.PlayerInfo info, int side, int seat)
        {
            var moved = view.Side != side || view.Seat != seat;
            ApplyRemoteVisual(view, info, peerId, side, seat);

            if (moved)
            {
                var target = SlotPosition(side, seat);
                _seatHomes[view.Button] = target;
                if (IsInsideTree())
                {
                    var button = view.Button;
                    button.PivotOffset = new Vector2(
                        (SlotWidth + ButtonPadX * 2f) * 0.5f,
                        (SlotHeight + ButtonPadY * 2f) * 0.5f);

                    var tween = CreateTween().SetParallel();
                    tween.TweenProperty(button, "position", target, 0.3f)
                        .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                    tween.TweenProperty(button, "scale", Vector2.One, 0.3f)
                        .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                }
                else
                {
                    view.Button.Position = target;
                }
            }
        }

        private void ApplyRemoteVisual(RemoteSeat view, CirnoSnowParty.Core.NetworkManager.PlayerInfo info, int peerId, int side, int seat)
        {
            view.Side = side;
            view.Seat = seat;
            view.Label.Text = info.Name;
            SetSeatMarkers(view.Button, peerId == 1, info.Ready);

            if (!ReferenceEquals(view.AvatarBytes, info.Avatar))
            {
                view.AvatarBytes = info.Avatar;
                var texture = AvatarTexture(info.Avatar);
                view.Avatar.Texture = texture;
                view.Avatar.Visible = texture != null;
            }

            var hasAvatar = view.Avatar.Visible;
            view.Label.Position = new Vector2(hasAvatar ? ButtonPadX + SlotWidth * 0.5f : ButtonPadX, ButtonPadY);
            view.Label.Size = new Vector2(hasAvatar ? SlotWidth * 0.5f : SlotWidth, SlotHeight);
        }

        private Vector2 SlotPosition(int side, int seat)
        {
            var positions = side == 1 ? _enemySlotPos : _allySlotPos;
            return positions[seat] - new Vector2(ButtonPadX, ButtonPadY);
        }

        private static Texture2D AvatarTexture(byte[] pngBytes)
        {
            if (pngBytes == null || pngBytes.Length == 0)
            {
                return null;
            }

            var image = new Image();
            return image.LoadPngFromBuffer(pngBytes) == Error.Ok
                ? ImageTexture.CreateFromImage(image)
                : null;
        }

        private void RefreshPlayerAvatarFromBytes(byte[] pngBytes)
        {
            var texture = AvatarTexture(pngBytes);
            if (texture == null)
            {
                return;
            }

            _playerAvatar.Texture = texture;
            _playerAvatar.Visible = true;
        }

        private void BuildVersusMark(Vector2 viewport)
        {
            var center = new Vector2(viewport.X * 0.5f, viewport.Y * 0.34f);
            const float letterWidth = 160f;
            const float letterAdvance = 108f;
            const float totalWidth = letterAdvance + letterWidth;

            var holder = new Control
            {
                Name = "VersusMark",
                Position = center - new Vector2(totalWidth * 0.5f, 120f),
                Size = new Vector2(totalWidth, 240f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
                PivotOffset = new Vector2(totalWidth * 0.5f, 120f),
            };
            AddChild(holder);

            holder.AddChild(MakeVersusLetter("V", new Color(0.80f, 0.14f, 0.18f), Vector2.Zero, letterWidth));
            holder.AddChild(MakeVersusLetter("S", new Color(0.14f, 0.34f, 0.72f), new Vector2(letterAdvance, 0f), letterWidth));

            holder.Scale = new Vector2(0.6f, 0.6f);
            holder.Modulate = new Color(1f, 1f, 1f, 0f);

            var tween = CreateTween().SetParallel();
            tween.TweenProperty(holder, "scale", Vector2.One, 0.45f)
                .SetDelay(0.35f)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(holder, "modulate:a", 1f, 0.3f).SetDelay(0.35f);
        }

        private static Label MakeVersusLetter(string text, Color color, Vector2 position, float width)
        {
            var label = new Label
            {
                Text = text,
                Position = position,
                Size = new Vector2(width, 240f),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            label.AddThemeFontSizeOverride("font_size", 200);
            label.AddThemeColorOverride("font_color", color);
            label.AddThemeColorOverride("font_outline_color", Colors.White);
            label.AddThemeConstantOverride("outline_size", 16);
            label.AddThemeColorOverride("font_shadow_color", new Color(0.1f, 0.1f, 0.2f, 0.35f));
            label.AddThemeConstantOverride("shadow_offset_x", 4);
            label.AddThemeConstantOverride("shadow_offset_y", 6);
            return label;
        }

        /// <summary>夹缝下方的开始按钮，复用主菜单 uiButton 预制体。</summary>
        private void BuildStartButton(Vector2 viewport)
        {
            var scene = GD.Load<PackedScene>("res://scenes/ui/common/uiButton.tscn");
            if (scene == null)
            {
                return;
            }

            _startButton = scene.Instantiate<Button>();
            _startButton.Name = "StartButton";
            _startButton.Text = "开始";
            _startButton.CustomMinimumSize = new Vector2(260f, 76f);
            _startButton.Size = new Vector2(260f, 76f);
            _startButton.Position = new Vector2(0f, viewport.Y - 150f);
            _startButton.PivotOffset = new Vector2(130f, 38f);
            _startButton.Pressed += OnStartPressed;
            AddChild(_startButton);

            _startHint = new Label
            {
                Text = string.Empty,
                Position = new Vector2(viewport.X * 0.5f - 220f, viewport.Y - 214f),
                Size = new Vector2(440f, 32f),
                HorizontalAlignment = HorizontalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Modulate = new Color(1f, 1f, 1f, 0f),
            };
            _startHint.AddThemeFontSizeOverride("font_size", 20);
            _startHint.AddThemeColorOverride("font_color", new Color(0.95f, 0.98f, 1f));
            _startHint.AddThemeColorOverride("font_outline_color", new Color(0.18f, 0.28f, 0.42f, 0.9f));
            _startHint.AddThemeConstantOverride("outline_size", 5);
            AddChild(_startHint);

            _roomActionButton = CreatePrefabButton("关闭房间",
                new Vector2(0f, viewport.Y - 150f), new Vector2(240f, 76f),
                new Color(1f, 0.55f, 0.55f));
            _roomActionButton.Visible = false;
            _roomActionButton.Pressed += OnRoomActionPressed;
            AddChild(_roomActionButton);

            // 等一帧拿到真实尺寸后，把两个按钮整体居中排一行
            GetTree().CreateTimer(0.05).Timeout += RelayoutBottomButtons;
            GetTree().CreateTimer(0.5).Timeout += RelayoutBottomButtons;
        }

        private void OnStartPressed()
        {
            var network = CirnoSnowParty.Core.NetworkManager.Instance;
            if (network == null || !network.IsOnline)
            {
                StartRequested?.Invoke();
                return;
            }

            if (network.IsHost)
            {
                if (!network.AllReady())
                {
                    ShowStartHint("还有玩家未准备");
                    return;
                }

                ShowStartHint("所有玩家已准备，游戏即将开始");
                _startButton.Disabled = true;
                StartRequested?.Invoke();
                return;
            }

            var ready = network.Players.TryGetValue(network.LocalId, out var info) && info.Ready;
            network.SetReady(!ready);
        }

        /// <summary>底部「开始/准备」与「关闭/退出」按钮整体居中，间距固定。</summary>
        private void RelayoutBottomButtons()
        {
            if (_startButton == null || _roomActionButton == null
                || !IsInstanceValid(_startButton) || !IsInstanceValid(_roomActionButton))
            {
                return;
            }

            var viewport = GetViewport().GetVisibleRect().Size;
            const float gap = 80f;

            var startWidth = Mathf.Max(_startButton.Size.X, 260f);
            var actionWidth = Mathf.Max(_roomActionButton.Size.X, 240f);
            var total = startWidth + gap + actionWidth;
            var x = (viewport.X - total) * 0.5f;
            var y = viewport.Y - 150f;

            _startButton.Size = new Vector2(startWidth, 76f);
            _roomActionButton.Size = new Vector2(actionWidth, 76f);

            _startButton.Position = new Vector2(x, y);
            _roomActionButton.Position = new Vector2(x + startWidth + gap, y);
        }

        private void OnRoomActionPressed()
        {
            var network = CirnoSnowParty.Core.NetworkManager.Instance;
            if (network == null || !network.IsOnline)
            {
                return;
            }

            if (network.IsHost)
            {
                ShowCloseRoomConfirm();
            }
            else
            {
                LeaveRoom(returnToJoinPanel: true);
            }
        }

        private void ShowCloseRoomConfirm()
        {
            var viewport = GetViewport().GetVisibleRect().Size;
            var overlay = new Control
            {
                Name = "CloseConfirm",
                MouseFilter = Control.MouseFilterEnum.Stop,
                ProcessMode = ProcessModeEnum.Always,
            };
            AddChild(overlay);
            overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

            var dim = new ColorRect { Color = new Color(0.06f, 0.10f, 0.18f, 0.62f) };
            overlay.AddChild(dim);
            dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

            var card = new Panel
            {
                Position = new Vector2((viewport.X - 560f) * 0.5f, (viewport.Y - 260f) * 0.5f),
                Size = new Vector2(560f, 260f),
            };
            card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.94f, 0.97f, 1f, 0.98f),
                BorderColor = new Color(0.72f, 0.42f, 0.42f),
                BorderWidthLeft = 3,
                BorderWidthTop = 3,
                BorderWidthRight = 3,
                BorderWidthBottom = 3,
                CornerRadiusTopLeft = 20,
                CornerRadiusTopRight = 20,
                CornerRadiusBottomLeft = 20,
                CornerRadiusBottomRight = 20,
            });
            overlay.AddChild(card);
            overlay.Modulate = new Color(1f, 1f, 1f, 0f);
            card.PivotOffset = card.Size * 0.5f;
            card.Scale = new Vector2(0.92f, 0.92f);

            var enter = CreateTween().SetParallel(true)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            enter.TweenProperty(overlay, "modulate:a", 1f, 0.16f);
            enter.TweenProperty(card, "scale", Vector2.One, 0.22f)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);

            var title = new Label
            {
                Text = "关闭房间？",
                Position = new Vector2(0f, 42f),
                Size = new Vector2(560f, 46f),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            title.AddThemeFontSizeOverride("font_size", 30);
            title.AddThemeColorOverride("font_color", new Color(0.55f, 0.18f, 0.20f));
            card.AddChild(title);

            var desc = new Label
            {
                Text = "关闭后房间内所有玩家都会被移出房间",
                Position = new Vector2(0f, 104f),
                Size = new Vector2(560f, 34f),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            desc.AddThemeFontSizeOverride("font_size", 19);
            desc.AddThemeColorOverride("font_color", new Color(0.34f, 0.42f, 0.52f));
            card.AddChild(desc);

            var confirm = CreatePrefabButton("确认关闭", new Vector2(96f, 172f), new Vector2(180f, 56f),
                new Color(1f, 0.55f, 0.55f));
            confirm.Pressed += () => CloseCloseConfirm(overlay, card, () => LeaveRoom(returnToJoinPanel: false));
            card.AddChild(confirm);

            var cancel = CreatePrefabButton("取消", new Vector2(294f, 172f), new Vector2(180f, 56f));
            cancel.Pressed += () => CloseCloseConfirm(overlay, card, null);
            card.AddChild(cancel);
        }

        /// <summary>关闭「关闭房间」确认框：淡出 + 缩小后再释放。</summary>
        private void CloseCloseConfirm(Control overlay, Panel card, System.Action afterClose)
        {
            if (!IsInstanceValid(overlay) || _confirmClosing)
            {
                return;
            }

            _confirmClosing = true;

            var exit = CreateTween().SetParallel(true)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
            exit.TweenProperty(overlay, "modulate:a", 0f, 0.14f);
            exit.TweenProperty(card, "scale", new Vector2(0.94f, 0.94f), 0.16f);
            exit.Chain().TweenCallback(Callable.From(() =>
            {
                if (IsInstanceValid(overlay))
                {
                    overlay.QueueFree();
                }

                _confirmClosing = false;
                afterClose?.Invoke();
            }));
        }

        private void LeaveRoom(bool returnToJoinPanel)
        {
            _leavingVoluntarily = true;

            CirnoSnowParty.Core.NetworkManager.Instance?.Leave();

            if (returnToJoinPanel && CirnoSnowParty.Core.GameState.Instance != null)
            {
                CirnoSnowParty.Core.GameState.Instance.ReturnToJoinPanel = true;
            }

            var transition = CirnoSnowParty.Core.SceneTransition.Instance;
            if (transition != null)
            {
                transition.Play("res://scenes/ui/screens/mainMenu.tscn", cameraMove: false);
            }
            else
            {
                GetTree().ChangeSceneToFile("res://scenes/ui/screens/mainMenu.tscn");
            }
        }

        private void ShowStartHint(string text)
        {
            if (_startHint == null)
            {
                return;
            }

            _startHint.Text = text;
            _startHint.Modulate = new Color(1f, 1f, 1f, 0f);
            var tween = CreateTween();
            tween.TweenProperty(_startHint, "modulate:a", 1f, 0.15f);
            tween.TweenInterval(1.6f);
            tween.TweenProperty(_startHint, "modulate:a", 0f, 0.3f);
        }

        /// <summary>座位按钮上的房主星标与准备标记。</summary>
        private static void AddSeatMarkers(Button button)
        {
            var star = new Label
            {
                Name = "HostStar",
                Text = "★",
                Position = new Vector2(6f, 2f),
                Size = new Vector2(28f, 28f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Visible = false,
            };
            star.AddThemeFontSizeOverride("font_size", 22);
            star.AddThemeColorOverride("font_color", new Color(1f, 0.82f, 0.22f));
            star.AddThemeColorOverride("font_outline_color", new Color(0.45f, 0.30f, 0.05f, 0.9f));
            star.AddThemeConstantOverride("outline_size", 4);
            button.AddChild(star);

            var ready = new Label
            {
                Name = "ReadyMark",
                Text = "✔",
                Position = new Vector2(4f, 2f),
                Size = new Vector2(28f, 28f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Visible = false,
            };
            ready.AddThemeFontSizeOverride("font_size", 20);
            ready.AddThemeColorOverride("font_color", new Color(0.18f, 0.72f, 0.36f));
            ready.AddThemeColorOverride("font_outline_color", new Color(1f, 1f, 1f, 0.9f));
            ready.AddThemeConstantOverride("outline_size", 4);
            button.AddChild(ready);
        }

        private static void SetSeatMarkers(Button button, bool isHost, bool isReady)
        {
            if (button == null)
            {
                return;
            }

            var star = button.GetNodeOrNull<Label>("HostStar");
            var ready = button.GetNodeOrNull<Label>("ReadyMark");

            if (star != null)
            {
                star.Visible = isHost;
            }

            if (ready != null)
            {
                ready.Visible = !isHost && isReady;
            }
        }

        /// <summary>采样 panelCurve 的 alpha，求出九宫格拉伸后某高度处的曲线边界 x。</summary>
        private float CurveBoundaryAt(float yNorm, bool left)
        {
            if (_curveImage == null)
            {
                return left ? _panelWidth * 0.5f : _panelWidth * 0.4f;
            }

            var width = _curveImage.GetWidth();
            var height = _curveImage.GetHeight();

            var sampleY = Mathf.Clamp((int)((left ? 1f - yNorm : yNorm) * (height - 1)), 0, height - 1);

            var boundary = width - 1;
            for (var x = 0; x < width; x++)
            {
                if (_curveImage.GetPixel(x, sampleY).A > 0.5f)
                {
                    boundary = x;
                    break;
                }
            }

            const float leftPatch = 186f;
            const float rightPatch = 20f;
            var middleTex = Mathf.Max(1f, width - leftPatch - rightPatch);
            var middlePanel = Mathf.Max(0f, _panelWidth - leftPatch - rightPatch);

            var panelX = boundary <= leftPatch
                ? boundary
                : leftPatch + (boundary - leftPatch) / middleTex * middlePanel;

            return left ? _panelWidth - panelX : panelX;
        }

        private void AnimateIn()
        {
            var viewport = GetViewport().GetVisibleRect().Size;
            var allyHome = new Vector2(viewport.X - _panelWidth, 0f);
            var enemyHome = new Vector2(0f, 0f);

            _rightRoot.Position = allyHome + new Vector2(_panelWidth + 40f, 0f);
            _leftRoot.Position = enemyHome - new Vector2(_panelWidth + 40f, 0f);

            var tween = CreateTween().SetParallel();
            tween.TweenProperty(_rightRoot, "position", allyHome, 0.45f)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(_leftRoot, "position", enemyHome, 0.45f)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(_rightRoot, "modulate:a", 1f, 0.25f);
            tween.TweenProperty(_leftRoot, "modulate:a", 1f, 0.25f);

            if (_startButton != null)
            {
                const float gap = 80f;
                var startWidth = Mathf.Max(_startButton.Size.X, 260f);
                var actionWidth = Mathf.Max(_roomActionButton?.Size.X ?? 240f, 240f);
                var total = startWidth + gap + actionWidth;
                var groupX = (viewport.X - total) * 0.5f;
                var home = new Vector2(groupX, viewport.Y - 150f);
                var actionHome = new Vector2(groupX + startWidth + gap, viewport.Y - 150f);

                _startButton.Position = home + new Vector2(0f, 160f);
                _startButton.Modulate = new Color(1f, 1f, 1f, 0f);

                var startTween = CreateTween().SetParallel();
                startTween.TweenProperty(_startButton, "position", home, 0.42f)
                    .SetDelay(0.55f)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                startTween.TweenProperty(_startButton, "modulate:a", 1f, 0.3f).SetDelay(0.55f);

                if (_roomActionButton != null && _roomActionButton.Visible)
                {
                    _roomActionButton.Position = actionHome + new Vector2(0f, 160f);
                    _roomActionButton.Modulate = new Color(1f, 1f, 1f, 0f);
                    var actionTween = CreateTween().SetParallel();
                    actionTween.TweenProperty(_roomActionButton, "position", actionHome, 0.42f)
                        .SetDelay(0.6f)
                        .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
                    actionTween.TweenProperty(_roomActionButton, "modulate:a", 1f, 0.3f).SetDelay(0.6f);
                }
            }

            if (_playerButton != null && _playerButton.Visible)
            {
                _playerButton.Modulate = new Color(1f, 1f, 1f, 0f);
                CreateTween().TweenProperty(_playerButton, "modulate:a", 1f, 0.3f).SetDelay(0.5f);
            }
        }

        /// <summary>填入玩家名（索引 0 起）。空位保持空白框。</summary>
        public void SetPlayers(string[] allies, string[] enemies)
        {
            // 目前只显示本地玩家；联机接入后可在此为其它格子创建按钮
        }
    }
}
