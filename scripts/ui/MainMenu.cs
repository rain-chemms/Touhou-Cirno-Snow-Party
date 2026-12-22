using Godot;
using CirnoSnowParty.Core;
using CirnoSnowParty.Gameplay;
using System.Collections.Generic;

namespace CirnoSnowParty.UI
{
    /// <summary>
    /// 主菜单：单一场景承载 3D 神社背景 + 菜单层 / 选择层 / 设置层。
    /// 相机与交互用「目标屏幕 + 过渡阶段」两个状态量统一驱动，避免快速点击时的竞争。
    /// </summary>
    public partial class MainMenu : Control
    {
        // 面板完全移出屏幕所需的横向位移（面板宽约 800）
        private const float ClosedOffsetX = 880f;

        private enum Screen
        {
            Menu,
            Select,
        }

        private enum Phase
        {
            Idle,
            Transitioning,
        }

        private static readonly Vector3 OverviewPos = new(11.5f, 13.0f, 18.5f);
        private static readonly Vector3 OverviewLook = new(0f, 2.0f, -6.0f);
        private static readonly Vector3 FocusPos = new(0.9f, 2.55f, 5.6f);
        private static readonly Vector3 FocusLook = new(1.25f, 1.45f, 0f);
        private static readonly Vector3 FocusPivot = new(0f, 1.0f, 0f);

        private Camera3D _camera;
        private Control _menuLayer;
        private Control _selectLayer;
        private Control _settingsLayer;
        private Showroom _stage;

        private Screen _screen = Screen.Menu;
        private Phase _phase = Phase.Idle;
        private Tween _cameraTween;
        private Tween _driftTween;
        private Tween _uiTween;
        private ulong _deadline;

        private enum SpellDragKind
        {
            None,
            AvailableCard,
            EquippedSlot,
        }

        private SpellDragKind _spellDragKind = SpellDragKind.None;
        private string _spellDragCardId = string.Empty;
        private int _spellDragSlot = -1;
        private Vector2 _spellDragStartPoint;
        private bool _spellDragActive;
        private Control _spellDragGhost;
        private Tween _spellDragScaleTween;
        private Control _spellDragSourceControl;
        private Control _spellDragWheelControl;
        private int _spellDragHoverSlot = -1;
        private Tween _spellDropPreviewFadeTween;
        private Tween _spellListReturnFadeTween;
        private Tween _spellDragFocusMaskFadeTween;
        private Tween _spellConfigWheelTween;
        private float _spellConfigWheelTargetDegrees;
        private Tween _selectSpellWheelTween;
        private float _selectSpellWheelTargetDegrees;
        private const float SpellDragThreshold = 8f;
        private Bitmap _rangedYinMask;
        private Bitmap _meleeYinMask;
        private int _yinPressHalf = -1;
        private int _yinHoverHalf = -1;
        private Tween _yinRangedScaleTween;
        private Tween _yinMeleeScaleTween;
        private Tween _yinRangedTiltTween;
        private Tween _yinMeleeTiltTween;
        private bool _yinRestPoseCaptured;
        private Vector2 _yinRangedRestScale = Vector2.One;
        private Vector2 _yinMeleeRestScale = Vector2.One;
        private float _yinRangedRestRotation;
        private float _yinMeleeRestRotation;
        private const float YinHoverScaleFactor = 1.2f;
        private const float YinHoverTiltDegrees = 5f;
        private const float YinHoverDuration = 0.2f;
        private const float YinTiltDuration = 0.1f;

        private bool _spellSwayActive;
        private float _spellSwayTime;
        private int _spellSwaySourceSlot = -1;
        private readonly bool[] _spellSwayCards = new bool[MaxSpellSlots];
        private static readonly Vector2 PanelHome = new(1120f, 0f);

        public override void _Ready()
        {




            _camera = GetNodeOrNull<Camera3D>("World/SubViewport/Stage/Camera3D");
            _stage = GetNodeOrNull<Showroom>("World/SubViewport/Stage");
            _menuLayer = GetNodeOrNull<Control>("MenuLayer");
            _selectLayer = GetNodeOrNull<Control>("SelectLayer");
            _settingsLayer = GetNodeOrNull<Control>("SettingsLayer");

            CirnoSnowParty.Core.InputBindings.EnsureDefaults();
            ApplyLayers();
            HookWorldClick();
            HookAllButtons(GetNodeOrNull<Control>("SelectLayer"));
            HookAllButtons(GetNodeOrNull<Control>("WeaponLayer"));
            HookAllButtons(GetNodeOrNull<Control>("ModeLayer"));
            HookUltimateCards();
            HookSpellCardButtons();
            RefreshYin();
            RefreshUltimateCards();
            CaptureYinRestPose();
            RefreshSpellPanel();
            InitializeSpellConfigWheel();
            InitializeSelectSpellWheel();
            ApplyCameraPose(CameraPoseFor(Screen.Menu));
            StartDrift();
            SetupNamePlate();
            SetupJoinRoomUi();
            SetupMusicRoomButton();
            SetupNetworkTestHooks();

            // 初始状态必须显式解锁，避免残留的 Disabled/MouseFilter 让整个界面点不动

            SetInteractive(true);
            if (_menuLayer != null)
            {
                _menuLayer.MouseFilter = MouseFilterEnum.Stop;
            }

            if (_selectLayer != null)
            {
                _selectLayer.MouseFilter = MouseFilterEnum.Ignore;
            }

            // 保险：若转场状态残留导致按钮仍被禁用，稳定后强制恢复
            GetTree().CreateTimer(0.9).Timeout += () =>
            {
                if (!IsInstanceValid(this) || !IsInsideTree())
                {
                    return;
                }

                if (_phase == Phase.Idle)
                {
                    SetInteractive(true);
                    SetMenuInteractive(true);
                }
            };

            if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--autostart") >= 0)
            {
                GetTree().CreateTimer(0.5).Timeout += OnStartPressed;
            }

            if (CirnoSnowParty.Core.GameState.Instance != null
                && CirnoSnowParty.Core.GameState.Instance.ReturnToJoinPanel)
            {
                CirnoSnowParty.Core.GameState.Instance.ReturnToJoinPanel = false;

                // 退出房间后：3D 背景回到角色选择视角，再加入房间面板
                _screen = Screen.Select;
                ApplyLayers();
                MoveCameraTo(CameraPoseFor(Screen.Select), 1.1f);
                SlidePanelTo(GetNodeOrNull<Control>("SelectLayer/Panel"), true, 0.32f);
                _stage?.BeginSelect();

                GetTree().CreateTimer(0.35).Timeout += OpenJoinDialog;
            }

            // 从地图选择返回：隐藏主菜单 UI，镜头由航拍落回角色选择视角
            // 同时走 GoTo(Select) 以便恢复 3D 角色模型与选择界面状态
            if (CirnoSnowParty.Core.GameState.Instance != null
                && CirnoSnowParty.Core.GameState.Instance.ReturnToModeSelect)
            {
                CirnoSnowParty.Core.GameState.Instance.ReturnToModeSelect = false;

                if (_menuLayer != null)
                {
                    _menuLayer.Visible = false;
                }

                // 起始：神社上方航拍（承接地图端镜头终点）
                ApplyCameraPose((OverviewPos + new Vector3(6f, 13f, 8f), OverviewLook));

                GetTree().CreateTimer(0.05).Timeout += () =>
                {
                    if (IsInstanceValid(this) && IsInsideTree())
                    {
                        GoTo(Screen.Select);   // 恢复角色模型 + 镜头 1.5s 落到选择位
                    }
                };

                GetTree().CreateTimer(1.15).Timeout += () =>
                {
                    if (IsInstanceValid(this) && IsInsideTree())
                    {
                        OnGoPressed();         // 模式选择卡片展开
                    }
                };
            }
        }

        // ---------------------------------------------------------------- 交互入口

        /// <summary>若个人名片板仍展开，则播放收起动画。</summary>
        private void CloseNameBoardIfOpen()
        {
            if (_nameBoardOpen && _nameBoard != null)
            {
                ToggleNameBoard();
            }
        }

        public override void _ExitTree()
        {
            var network = CirnoSnowParty.Core.NetworkManager.Instance;
            if (network != null && _joinHooked)
            {
                network.Connected -= OnNetworkConnected;
                network.ConnectionFailed -= OnNetworkConnectionFailed;
                network.RoomInfoReceived -= OnRoomInfoReceived;
                network.JoinRejected -= OnJoinRejected;
                network.ServerDisconnected -= OnJoinServerDisconnected;
                _joinHooked = false;
            }

            if (network != null && _joinPanelHooked)
            {
                network.RoomsChanged -= RefreshRoomList;
                _joinPanelHooked = false;
            }
        }

        /// <summary>主菜单按钮区增加「音乐室」入口。</summary>
        private void SetupMusicRoomButton()
        {
            var menu = GetNodeOrNull<VBoxContainer>("MenuLayer/Menu");
            if (menu == null || menu.GetNodeOrNull<Button>("MusicRoomButton") != null)
            {
                return;
            }

            var scene = GD.Load<PackedScene>("res://scenes/ui/common/uiButton.tscn");
            if (scene == null)
            {
                return;
            }

            var button = scene.Instantiate<Button>();
            button.Name = "MusicRoomButton";
            button.Text = "音乐室";
            button.CustomMinimumSize = new Vector2(260f, 64f);
            button.Pressed += () =>
            {
                var transition = CirnoSnowParty.Core.SceneTransition.Instance;
                if (transition != null)
                {
                    transition.Play("res://scenes/musicRoom/musicRoom.tscn", cameraMove: false);
                }
                else
                {
                    GetTree().ChangeSceneToFile("res://scenes/musicRoom/musicRoom.tscn");
                }
            };

            menu.AddChild(button);

            var quit = menu.GetNodeOrNull<Button>("QuitButton");
            if (quit != null)
            {
                menu.MoveChild(button, quit.GetIndex());
            }

            HookMenuButton(button);
        }

        // ---------------------------------------------------------------- 联机：加入房间

        private void SetupJoinRoomUi()
        {
            var modeLayer = GetNodeOrNull<Control>("ModeLayer");
            if (modeLayer == null)
            {
                return;
            }

            var scene = GD.Load<PackedScene>("res://scenes/ui/common/uiButton.tscn");
            if (scene == null)
            {
                return;
            }

            var joinButton = scene.Instantiate<Button>();
            joinButton.Name = "JoinRoomButton";
            joinButton.Text = "加入房间";
            joinButton.Size = new Vector2(280f, 64f);
            joinButton.CustomMinimumSize = new Vector2(280f, 64f);

            _joinButtonHome = new Vector2(1920f * 0.5f - 140f, 940f);
            joinButton.Position = new Vector2(_joinButtonHome.X, 1080f + 90f);
            joinButton.Modulate = new Color(1f, 1f, 1f, 0f);
            joinButton.Visible = false;
            joinButton.Pressed += BeginJoinPanel;
            modeLayer.AddChild(joinButton);
            _joinButton = joinButton;

            // 跟随模式选择层显示/隐藏：从屏幕底边弹出、收起
            modeLayer.VisibilityChanged += () => AnimateJoinButton(modeLayer.Visible);
            if (modeLayer.Visible)
            {
                AnimateJoinButton(true, animated: false);
            }

            HookNetworkEvents();
        }

        /// <summary>命令行网络测试：--net-test-client 或 --net-test-client=IP:PORT 自动加入。</summary>
        private void SetupNetworkTestHooks()
        {
            var args = OS.GetCmdlineUserArgs();
            var enabled = false;
            foreach (var arg in args)
            {
                if (arg == "--net-test-client" || arg.StartsWith("--net-test-client="))
                {
                    enabled = true;
                    break;
                }
            }

            if (!enabled)
            {
                return;
            }

            var ip = "127.0.0.1";
            var port = CirnoSnowParty.Core.NetworkManager.DefaultPort;

            foreach (var arg in args)
            {
                if (!arg.StartsWith("--net-test-client="))
                {
                    continue;
                }

                var target = arg.Substring("--net-test-client=".Length);
                var parts = target.Split(':');
                if (parts.Length == 2 && int.TryParse(parts[1], out var parsedPort))
                {
                    ip = parts[0];
                    port = parsedPort;
                }
            }

            GetTree().CreateTimer(1.2).Timeout += () =>
            {
                HookNetworkEvents();
                _joining = true;
                GD.Print($"[NetTest] client join {ip}:{port}");
                CirnoSnowParty.Core.NetworkManager.Instance?.Join(ip, port);
            };
        }

        /// <summary>加入房间按钮：从屏幕底边滑入/滑出，并伴随淡入淡出。</summary>
        private void AnimateJoinButton(bool show, bool animated = true)
        {
            if (_joinButton == null)
            {
                return;
            }

            _joinTween?.Kill();

            var targetY = show ? _joinButtonHome.Y : 1080f + 90f;

            if (!animated)
            {
                _joinButton.Position = new Vector2(_joinButtonHome.X, targetY);
                _joinButton.Modulate = new Color(1f, 1f, 1f, show ? 1f : 0f);
                _joinButton.Visible = show;
                return;
            }

            _joinButton.Visible = true;

            _joinTween = CreateTween().SetParallel(true);

            if (show)
            {
                _joinTween.TweenProperty(_joinButton, "position:y", targetY, 0.42f)
                    .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            }
            else
            {
                _joinTween.TweenProperty(_joinButton, "position:y", targetY, 0.32f)
                    .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
            }

            _joinTween.TweenProperty(_joinButton, "modulate:a", show ? 1f : 0f, show ? 0.3f : 0.25f);

            if (!show)
            {
                _joinTween.Chain().TweenCallback(Callable.From(() =>
                {
                    if (IsInstanceValid(_joinButton))
                    {
                        _joinButton.Visible = false;
                    }
                }));
            }
        }

        private void HookNetworkEvents()
        {
            if (_joinHooked)
            {
                return;
            }

            var network = CirnoSnowParty.Core.NetworkManager.Instance;
            if (network == null)
            {
                return;
            }

            _joinHooked = true;
            network.Connected += OnNetworkConnected;
            network.ConnectionFailed += OnNetworkConnectionFailed;
            network.RoomInfoReceived += OnRoomInfoReceived;
            network.JoinRejected += OnJoinRejected;
            network.ServerDisconnected += OnJoinServerDisconnected;
        }

        /// <summary>点击加入房间：先收起模式卡片，再打开局域网面板。</summary>
        private void BeginJoinPanel()
        {
            var modeLayer = GetNodeOrNull<Control>("ModeLayer");
            if (modeLayer == null)
            {
                OpenJoinDialog();
                return;
            }

            AnimateJoinButton(false);
            AnimateCards(false);

            GetTree().CreateTimer(0.34).Timeout += () =>
            {
                if (!IsInstanceValid(this) || !IsInsideTree())
                {
                    return;
                }

                modeLayer.Visible = false;
                OpenJoinDialog();
            };
        }

        private void OpenJoinDialog()
        {
            if (_joinDialog == null)
            {
                BuildJoinPanel();
            }

            _joinDialog.Visible = true;
            _joinDialog.Modulate = new Color(1f, 1f, 1f, 0f);
            CreateTween().TweenProperty(_joinDialog, "modulate:a", 1f, 0.22f);

            CirnoSnowParty.Core.NetworkManager.Instance?.StartDiscovery();
            RefreshRoomList();
        }

        private void CloseJoinPanel(bool returnToModeSelect = true)
        {
            if (_joinDialog == null || !_joinDialog.Visible)
            {
                return;
            }

            CirnoSnowParty.Core.NetworkManager.Instance?.StopDiscovery();

            _roomFilterPopup?.Hide();
            CloseNameBoardIfOpen();

            var panel = _joinDialog;
            panel.MouseFilter = Control.MouseFilterEnum.Ignore;

            var tween = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
            tween.TweenProperty(panel, "modulate:a", 0f, 0.16f);
            tween.TweenCallback(Callable.From(() =>
            {
                if (IsInstanceValid(panel))
                {
                    panel.Visible = false;
                }

                if (returnToModeSelect)
                {
                    RestoreModeSelectAfterJoinPanel();
                }
            }));
        }

        private void RestoreModeSelectAfterJoinPanel()
        {

            var modeLayer = GetNodeOrNull<Control>("ModeLayer");
            if (modeLayer == null)
            {
                return;
            }

            // 保证回到模式选择时卡片已创建、底层是角色选择界面
            if (_screen != Screen.Select)
            {
                _screen = Screen.Select;
                ApplyLayers();
            }

            modeLayer.Visible = true;
            var dim = modeLayer.GetNodeOrNull<Control>("Dim");
            if (dim != null)
            {
                dim.Modulate = Colors.White;
            }

            EnsureModeCards();
            _modeAnimating = false;
            AnimateCards(true);
        }

        private void BuildJoinPanel()
        {
            _joinDialog = new Control
            {
                Name = "JoinPanel",
                MouseFilter = Control.MouseFilterEnum.Stop,
            };
            AddChild(_joinDialog);
            _joinDialog.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

            var dim = new ColorRect
            {
                Color = new Color(0.06f, 0.12f, 0.20f, 0.55f),
                MouseFilter = Control.MouseFilterEnum.Stop,
            };
            _joinDialog.AddChild(dim);
            dim.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

            // 左侧：本地连接
            var localCard = new Panel
            {
                Position = new Vector2(110f, 210f),
                Size = new Vector2(560f, 540f),
            };
            localCard.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.94f, 0.97f, 1f, 0.98f),
                BorderColor = new Color(0.42f, 0.58f, 0.78f),
                BorderWidthLeft = 3,
                BorderWidthTop = 3,
                BorderWidthRight = 3,
                BorderWidthBottom = 3,
                CornerRadiusTopLeft = 24,
                CornerRadiusTopRight = 24,
                CornerRadiusBottomLeft = 24,
                CornerRadiusBottomRight = 24,
            });
            _joinDialog.AddChild(localCard);

            var localTitle = new Label
            {
                Text = "本地连接",
                Position = new Vector2(0f, 28f),
                Size = new Vector2(560f, 42f),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            localTitle.AddThemeFontSizeOverride("font_size", 30);
            localTitle.AddThemeColorOverride("font_color", new Color(0.14f, 0.28f, 0.44f));
            localCard.AddChild(localTitle);

            _joinIpEdit = new LineEdit
            {
                Text = "127.0.0.1",
                PlaceholderText = "房主 IP",
                Position = new Vector2(40f, 110f),
                Size = new Vector2(480f, 52f),
            };
            localCard.AddChild(_joinIpEdit);

            _joinPortEdit = new LineEdit
            {
                Text = CirnoSnowParty.Core.NetworkManager.DefaultPort.ToString(),
                PlaceholderText = "端口",
                Position = new Vector2(40f, 180f),
                Size = new Vector2(200f, 52f),
            };
            localCard.AddChild(_joinPortEdit);

            _joinStatus = new Label
            {
                Text = "输入房主的 IP 与端口，或从右侧列表选择",
                Position = new Vector2(30f, 250f),
                Size = new Vector2(500f, 60f),
                HorizontalAlignment = HorizontalAlignment.Center,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            _joinStatus.AddThemeFontSizeOverride("font_size", 18);
            _joinStatus.AddThemeColorOverride("font_color", new Color(0.45f, 0.38f, 0.32f));
            localCard.AddChild(_joinStatus);

            var join = CreateDialogButton("加入", new Vector2(310f, 340f), new Vector2(210f, 58f));
            join.Pressed += ConfirmJoin;
            localCard.AddChild(join);

            // 右侧：局域网房间列表
            var roomsCard = new Panel
            {
                Position = new Vector2(730f, 210f),
                Size = new Vector2(1020f, 540f),
            };
            roomsCard.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.94f, 0.97f, 1f, 0.98f),
                BorderColor = new Color(0.42f, 0.58f, 0.78f),
                BorderWidthLeft = 3,
                BorderWidthTop = 3,
                BorderWidthRight = 3,
                BorderWidthBottom = 3,
                CornerRadiusTopLeft = 24,
                CornerRadiusTopRight = 24,
                CornerRadiusBottomLeft = 24,
                CornerRadiusBottomRight = 24,
            });
            _joinDialog.AddChild(roomsCard);

            var roomsTitle = new Label
            {
                Text = "局域网房间",
                Position = new Vector2(32f, 16f),
                Size = new Vector2(360f, 64f),
                VerticalAlignment = VerticalAlignment.Center,
            };
            roomsTitle.AddThemeFontSizeOverride("font_size", 28);
            roomsTitle.AddThemeColorOverride("font_color", new Color(0.14f, 0.28f, 0.44f));
            roomsCard.AddChild(roomsTitle);

            _joinFilterButton = CreateDialogButton("全部模式", new Vector2(470f, 16f), new Vector2(220f, 64f));
            _joinFilterButton.AddThemeFontSizeOverride("font_size", 18);
            _joinFilterButton.Pressed += ToggleRoomFilterMenu;
            roomsCard.AddChild(_joinFilterButton);

            _joinRefreshButton = CreateDialogButton("刷新", new Vector2(740f, 16f), new Vector2(220f, 64f));
            _joinRefreshButton.AddThemeFontSizeOverride("font_size", 18);
            _joinRefreshButton.Pressed += RefreshRoomSearch;
            roomsCard.AddChild(_joinRefreshButton);

            var divider = new ColorRect
            {
                Color = new Color(0.55f, 0.65f, 0.78f, 0.55f),
                Position = new Vector2(28f, 96f),
                Size = new Vector2(964f, 2f),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            roomsCard.AddChild(divider);

            var scroll = new ScrollContainer
            {
                Position = new Vector2(28f, 108f),
                Size = new Vector2(964f, 382f),
                HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            };
            roomsCard.AddChild(scroll);

            _joinRoomList = new VBoxContainer
            {
                Size = new Vector2(944f, 0f),
                CustomMinimumSize = new Vector2(944f, 0f),
            };
            _joinRoomList.AddThemeConstantOverride("separation", 12);
            scroll.AddChild(_joinRoomList);

            _joinRoomHint = new Label
            {
                Text = "正在搜索局域网房间…",
                Position = new Vector2(0f, 508f),
                Size = new Vector2(1020f, 26f),
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            _joinRoomHint.AddThemeFontSizeOverride("font_size", 18);
            _joinRoomHint.AddThemeColorOverride("font_color", new Color(0.45f, 0.52f, 0.62f));
            roomsCard.AddChild(_joinRoomHint);

            // 左下角返回：复用主界面按钮素材与动画
            var back = CreateDialogButton("返回", new Vector2(90f, 930f), new Vector2(240f, 64f));
            back.Pressed += () => CloseJoinPanel();

            // 兜底：某些情况下首次点击可能只用于恢复窗口焦点，GuiInput 直接兜住
            back.GuiInput += e =>
            {
                if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                {
                    CloseJoinPanel();
                }
            };
            _joinDialog.AddChild(back);

            if (!_joinPanelHooked)
            {
                _joinPanelHooked = true;
                var network = CirnoSnowParty.Core.NetworkManager.Instance;
                if (network != null)
                {
                    network.RoomsChanged += RefreshRoomList;
                }
            }
        }

        private void RefreshRoomList()
        {
            if (_joinRoomList == null || !IsInstanceValid(_joinRoomList) || !IsInsideTree())
            {
                return;
            }

            foreach (var child in _joinRoomList.GetChildren())
            {
                // 立即从容器移除，避免下一轮统计/布局仍把旧行算进去
                _joinRoomList.RemoveChild(child);
                child.QueueFree();
            }

            var network = CirnoSnowParty.Core.NetworkManager.Instance;
            var rooms = network?.Rooms;

            if (rooms == null || rooms.Count == 0)
            {
                if (_joinRoomHint != null)
                {
                    _joinRoomHint.Text = "正在搜索局域网房间…";
                }

                return;
            }

            var shown = 0;
            foreach (var room in rooms)
            {
                if (RoomMatchesFilter(room.ModeName))
                {
                    shown++;
                }
            }

            if (_joinRoomHint != null)
            {
                _joinRoomHint.Text = shown == 0 ? "没有符合筛选条件的房间" : $"发现 {shown} 个房间";
            }

            foreach (var room in rooms)
            {
                var target = room;
                var filtered = RoomMatchesFilter(target.ModeName);

                if (!filtered)
                {
                    continue;
                }

                var full = target.Players >= CirnoSnowParty.Core.NetworkManager.MaxPlayers;
                var row = CreateDialogButton(
                    $"{target.Name}    {target.ModeName} · {target.MapName}    {target.Players}/16 人    {target.Ip}:{target.Port}"
                    + (full ? "    [已满]" : string.Empty),
                    Vector2.Zero,
                    new Vector2(944f, 82f));
                row.AddThemeFontSizeOverride("font_size", 20);
                row.CustomMinimumSize = new Vector2(944f, 82f);

                if (row is CirnoSnowParty.UI.UiButtonFx fx)
                {
                    fx.HoverScale = 1.02f;
                    fx.HoverTiltDegrees = 0.4f;
                }

                if (full)
                {
                    row.Disabled = true;
                    row.Modulate = new Color(1f, 1f, 1f, 0.55f);
                    _joinRoomList.AddChild(row);
                    continue;
                }
                row.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

                row.Pressed += () =>
                {
                    _joinIpEdit.Text = target.Ip;
                    _joinPortEdit.Text = target.Port.ToString();
                    ConfirmJoin();
                };

                _joinRoomList.AddChild(row);
            }
        }

        /// <summary>模式筛选：下拉多选；一个都不选时显示全部房间。</summary>
        private void ToggleRoomFilterMenu()
        {
            if (_roomFilterPopup == null)
            {
                BuildRoomFilterPopup();
            }

            if (_roomFilterPopup.Visible)
            {
                _roomFilterPopup.Hide();
                return;
            }

            RefreshRoomFilterOptions();
            _roomFilterPopup.Position = (Vector2I)(_joinFilterButton.GlobalPosition + new Vector2(0f, _joinFilterButton.Size.Y + 6f));
            _roomFilterPopup.Popup();
        }

        private void BuildRoomFilterPopup()
        {
            _roomFilterPopup = new PopupPanel { Name = "RoomFilterPopup" };
            _roomFilterPopup.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.96f, 0.99f, 1f, 0.99f),
                BorderColor = new Color(0.45f, 0.60f, 0.80f),
                BorderWidthLeft = 2,
                BorderWidthTop = 2,
                BorderWidthRight = 2,
                BorderWidthBottom = 2,
                CornerRadiusTopLeft = 14,
                CornerRadiusTopRight = 14,
                CornerRadiusBottomLeft = 14,
                CornerRadiusBottomRight = 14,
                ContentMarginLeft = 12,
                ContentMarginTop = 10,
                ContentMarginRight = 12,
                ContentMarginBottom = 10,
            });
            _joinDialog.AddChild(_roomFilterPopup);

            var box = new VBoxContainer { CustomMinimumSize = new Vector2(230f, 0f) };
            box.AddThemeConstantOverride("separation", 2);
            _roomFilterPopup.AddChild(box);

            foreach (var (id, titleText) in RoomFilters)
            {
                // 训练室是单机玩法，不参与局域网房间筛选
                if (id == "all" || id == "training")
                {
                    continue;
                }

                var optionId = id;
                var option = new Button
                {
                    Text = titleText,
                    Alignment = HorizontalAlignment.Left,
                    Flat = true,
                    CustomMinimumSize = new Vector2(220f, 36f),
                };
                option.AddThemeFontSizeOverride("font_size", 19);
                option.Pressed += () =>
                {
                    if (!_selectedRoomModes.Remove(optionId))
                    {
                        _selectedRoomModes.Add(optionId);
                    }

                    UpdateRoomFilterLabel();
                    RefreshRoomFilterOptions();
                    RefreshRoomList();
                };

                _roomFilterOptions.Add((optionId, option));
                box.AddChild(option);
            }

            RefreshRoomFilterOptions();
        }

        private void RefreshRoomFilterOptions()
        {
            foreach (var (id, option) in _roomFilterOptions)
            {
                var selected = _selectedRoomModes.Contains(id);
                option.Text = (selected ? "●  " : "○  ") + CirnoSnowParty.Core.GameState.ModeTitle(id);
                option.AddThemeColorOverride("font_color",
                    selected ? new Color(0.14f, 0.32f, 0.52f) : new Color(0.30f, 0.38f, 0.48f));
            }
        }

        private void UpdateRoomFilterLabel()
        {
            if (_joinFilterButton == null)
            {
                return;
            }

            _joinFilterButton.Text = _selectedRoomModes.Count == 0
                ? "全部模式"
                : $"已选 {_selectedRoomModes.Count} 种模式";
        }

        /// <summary>筛选集合里存的是模式 id，房间列表给的是显示名，需要按标题比较。</summary>
        private bool RoomMatchesFilter(string modeName)
        {
            if (_selectedRoomModes.Count == 0)
            {
                return true;
            }

            foreach (var id in _selectedRoomModes)
            {
                if (CirnoSnowParty.Core.GameState.ModeTitle(id) == modeName)
                {
                    return true;
                }
            }

            return false;
        }

        private void RefreshRoomSearch()
        {
            CirnoSnowParty.Core.NetworkManager.Instance?.RefreshDiscovery();
            RefreshRoomList();
        }

        private void OnJoinPanelClosed()
        {
            CloseJoinPanel();
        }

        /// <summary>弹窗/面板按钮复用主界面按钮预制体（带悬停/点击动画）。</summary>
        private static Button CreateDialogButton(string text, Vector2 position, Vector2 size, Color? tint = null)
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

        private void ConfirmJoin()
        {
            if (_joining)
            {
                return;
            }

            var ip = _joinIpEdit.Text.Trim();
            if (!int.TryParse(_joinPortEdit.Text.Trim(), out var port) || port <= 0 || port > 65535)
            {
                _joinStatus.Text = "端口号无效";
                return;
            }

            var network = CirnoSnowParty.Core.NetworkManager.Instance;
            if (network == null || !network.Join(ip, port))
            {
                _joinStatus.Text = "无法创建连接，请检查 IP/端口";
                return;
            }

            _joining = true;
            _joinStatus.Text = "正在连接…";
            HookNetworkEvents();
        }

        private void OnNetworkConnected()
        {
            if (!_joining)
            {
                return;
            }

            // 已连上，等待房主同步地图信息后再进入房间
            if (_joinStatus != null)
            {
                _joinStatus.Text = "已连接，正在同步房间…";
            }

            GetTree().CreateTimer(2.0).Timeout += () =>
            {
                if (_joining)
                {
                    JoinResolved();
                }
            };
        }

        private void OnRoomInfoReceived()
        {
            if (_joining)
            {
                JoinResolved();
            }
        }

        /// <summary>进入房主所在的房间场景。</summary>
        private void JoinResolved()
        {
            CirnoSnowParty.Core.NetworkManager.Instance?.StopDiscovery();
            if (!_joining)
            {
                return;
            }

            _joining = false;

            var network = CirnoSnowParty.Core.NetworkManager.Instance;
            var state = CirnoSnowParty.Core.GameState.Instance;

            if (state != null)
            {
                state.ShowRoomPlayerPanels = true;
                if (network != null)
                {
                    state.MapId = network.RoomMapId;
                }
            }

            if (_joinDialog != null)
            {
                _joinDialog.Visible = false;
            }

            var scenePath = network?.RoomScene ?? "res://scenes/rooms/shrineHub.tscn";
            var transition = CirnoSnowParty.Core.SceneTransition.Instance;
            if (transition != null)
            {
                transition.Play(scenePath, cameraMove: false);
            }
            else
            {
                GetTree().ChangeSceneToFile(scenePath);
            }
        }

        private void OnJoinRejected(string reason)
        {
            _joining = false;

            if (_joinDialog == null)
            {
                OpenJoinDialog();
            }

            _joinDialog.Visible = true;

            if (_joinStatus != null)
            {
                _joinStatus.Text = reason;
            }
        }

        private void OnJoinServerDisconnected()
        {
            if (!_joining)
            {
                return;
            }

            _joining = false;

            if (_joinDialog == null)
            {
                OpenJoinDialog();
            }

            _joinDialog.Visible = true;
            if (_joinStatus != null)
            {
                _joinStatus.Text = "无法加入房间：连接已被房主关闭";
            }
        }

        private void OnNetworkConnectionFailed()
        {
            _joining = false;
            if (_joinStatus != null)
            {
                _joinStatus.Text = "连接失败：房主未开房或 IP/端口错误";
            }
        }

        /// <summary>右侧拉出的「身份证式名片板」：国徽位置为头像，右侧为姓名。</summary>
        private void SetupNamePlate()
        {
            var layer = GetNodeOrNull<Control>("MenuLayer");
            if (layer == null)
            {
                return;
            }

            const float boardWidth = 560f;
            const float boardHeight = 192f;
            const float closedX = 1920f + 4f;

            _nameBoard = new Control
            {
                Name = "NameBoard",
                Position = new Vector2(1920f - boardWidth - 8f, 24f),
                Size = new Vector2(boardWidth, boardHeight),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            layer.AddChild(_nameBoard);

            // 卡面：浅灰底 + 细边框 + 投影，模拟身份证
            var frame = new Panel
            {
                Size = new Vector2(boardWidth, boardHeight),
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            frame.AddThemeStyleboxOverride("panel", new StyleBoxFlat
            {
                BgColor = new Color(0.93f, 0.95f, 0.98f, 0.97f),
                BorderColor = new Color(0.55f, 0.65f, 0.78f, 0.9f),
                BorderWidthLeft = 3,
                BorderWidthTop = 3,
                BorderWidthRight = 3,
                BorderWidthBottom = 3,
                CornerRadiusTopLeft = 18,
                CornerRadiusTopRight = 18,
                CornerRadiusBottomLeft = 18,
                CornerRadiusBottomRight = 18,
                ShadowColor = new Color(0.1f, 0.18f, 0.3f, 0.25f),
                ShadowSize = 8,
                ShadowOffset = new Vector2(0f, 4f),
            });
            _nameBoard.AddChild(frame);

            // 头像位（原“国徽”位置）
            var avatarButton = new CirnoSnowParty.UI.UiButtonFx
            {
                Name = "AvatarButton",
                Position = new Vector2(22f, 24f),
                Size = new Vector2(112f, 112f),
                HoverScale = 1.05f,
                HoverTiltDegrees = 1.5f,
            };

            // 不画按钮自身边框：圆环完全交给 avatarCircle 着色器，避免双环
            var avatarStyle = new StyleBoxFlat
            {
                BgColor = new Color(0.82f, 0.88f, 0.95f, 1f),
                CornerRadiusTopLeft = 56,
                CornerRadiusTopRight = 56,
                CornerRadiusBottomLeft = 56,
                CornerRadiusBottomRight = 56,
            };
            avatarButton.AddThemeStyleboxOverride("normal", avatarStyle);
            avatarButton.AddThemeStyleboxOverride("hover", avatarStyle);
            avatarButton.AddThemeStyleboxOverride("pressed", avatarStyle);
            avatarButton.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            avatarButton.Pressed += OpenAvatarDialog;
            _nameBoard.AddChild(avatarButton);

            _avatarImage = new TextureRect
            {
                // 铺满整个头像按钮，由 shader 裁成圆形并与头像环相切
                Position = Vector2.Zero,
                Size = new Vector2(112f, 112f),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Visible = false,
            };

            var avatarShader = GD.Load<Shader>("res://gameAsset/shaders/avatarCircle.gdshader");
            if (avatarShader != null)
            {
                _avatarImage.Material = new ShaderMaterial { Shader = avatarShader };
            }

            avatarButton.AddChild(_avatarImage);

            _avatarHint = new Label
            {
                Text = "头像",
                Position = Vector2.Zero,
                Size = new Vector2(112f, 112f),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _avatarHint.AddThemeFontSizeOverride("font_size", 20);
            _avatarHint.AddThemeColorOverride("font_color", new Color(0.35f, 0.46f, 0.60f));
            avatarButton.AddChild(_avatarHint);

            // 姓名区
            var hint = new Label
            {
                Text = "姓名",
                Position = new Vector2(158f, 36f),
                Size = new Vector2(56f, 32f),
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            hint.AddThemeFontSizeOverride("font_size", 20);
            hint.AddThemeColorOverride("font_color", new Color(0.42f, 0.50f, 0.60f));
            _nameBoard.AddChild(hint);

            var root = new CirnoSnowParty.UI.UiButtonFx
            {
                Name = "NamePlate",
                Flat = true,
                Text = string.Empty,
                MouseFilter = Control.MouseFilterEnum.Stop,
                Position = new Vector2(216f, 24f),
                Size = new Vector2(320f, 64f),
            };
            root.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
            root.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
            root.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
            root.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

            var outer = MakeRoundedPanel(new Color(0.42f, 0.62f, 0.86f), 30, 2, new Color(0.20f, 0.36f, 0.58f));
            outer.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            root.AddChild(outer);

            var inner = MakeRoundedPanel(new Color(0.97f, 0.99f, 1f), 24, 0, Colors.Transparent);
            inner.Position = new Vector2(8f, 8f);
            inner.Size = new Vector2(304f, 48f);
            root.AddChild(inner);

            _nameLabel = new Label
            {
                Text = PlayerName(),
                Position = new Vector2(8f, 8f),
                Size = new Vector2(304f, 48f),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            _nameLabel.AddThemeFontSizeOverride("font_size", 24);
            _nameLabel.AddThemeColorOverride("font_color", new Color(0.12f, 0.28f, 0.46f));
            root.AddChild(_nameLabel);

            root.Pressed += OpenNameEditor;
            _nameBoard.AddChild(root);
            _namePlateButton = root;

            // 卡片下方的可配置信息
            BuildCardFieldRow("能力", 112f,
                () => CirnoSnowParty.Core.GameState.Instance?.Ability ?? string.Empty,
                v => { if (CirnoSnowParty.Core.GameState.Instance != null) CirnoSnowParty.Core.GameState.Instance.Ability = v; });
            BuildCardFieldRow("种族", 146f,
                () => CirnoSnowParty.Core.GameState.Instance?.Race ?? string.Empty,
                v => { if (CirnoSnowParty.Core.GameState.Instance != null) CirnoSnowParty.Core.GameState.Instance.Race = v; });

            // 左侧拉手
            _nameHandle = new CirnoSnowParty.UI.UiButtonFx
            {
                Name = "NameHandle",
                Text = "个人名片",
                Position = new Vector2(-122f, 32f),
                Size = new Vector2(118f, 128f),
                HoverScale = 1.08f,
                HoverTiltDegrees = 2f,
            };
            _nameHandle.AddThemeFontSizeOverride("font_size", 20);
            _nameHandle.Pressed += ToggleNameBoard;
            _nameBoard.AddChild(_nameHandle);

            _nameBoard.Position = new Vector2(closedX, 24f);
            RefreshAvatar();
        }

        /// <summary>名片下方的一行：固定标题 + 可点击编辑的值。</summary>
        private void BuildCardFieldRow(string caption, float y, System.Func<string> get, System.Action<string> set)
        {
            var captionLabel = new Label
            {
                Text = caption,
                Position = new Vector2(160f, y),
                Size = new Vector2(64f, 28f),
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            captionLabel.AddThemeFontSizeOverride("font_size", 18);
            captionLabel.AddThemeColorOverride("font_color", new Color(0.40f, 0.47f, 0.56f));
            _nameBoard.AddChild(captionLabel);

            var valueLabel = new Label
            {
                Text = get(),
                Position = new Vector2(228f, y),
                Size = new Vector2(300f, 28f),
                VerticalAlignment = VerticalAlignment.Center,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            valueLabel.AddThemeFontSizeOverride("font_size", 18);
            valueLabel.AddThemeColorOverride("font_color", new Color(0.18f, 0.28f, 0.40f));
            _nameBoard.AddChild(valueLabel);

            var hit = new CirnoSnowParty.UI.UiButtonFx
            {
                Flat = true,
                Position = new Vector2(224f, y - 3f),
                Size = new Vector2(310f, 32f),
                HoverScale = 1.02f,
                HoverTiltDegrees = 0f,
            };
            hit.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
            hit.AddThemeStyleboxOverride("hover", new StyleBoxEmpty());
            hit.AddThemeStyleboxOverride("pressed", new StyleBoxEmpty());
            hit.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            hit.Pressed += () => OpenCardFieldEditor(valueLabel, y, set);
            _nameBoard.AddChild(hit);
        }

        /// <summary>在名片对应行上就地编辑“能力/种族”。</summary>
        private void OpenCardFieldEditor(Label target, float y, System.Action<string> apply)
        {
            CommitCardEditor();

            var editor = new LineEdit
            {
                Text = target.Text,
                Position = new Vector2(224f, y - 4f),
                Size = new Vector2(310f, 32f),
                MaxLength = 20,
                Flat = true,
            };
            editor.AddThemeFontSizeOverride("font_size", 18);
            editor.AddThemeColorOverride("font_color", new Color(0.18f, 0.28f, 0.40f));
            editor.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
            editor.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

            _cardEditor = editor;
            _cardEditorTarget = target;
            _cardEditorApply = apply;

            editor.TextSubmitted += _ => CommitCardEditor();
            editor.FocusExited += CommitCardEditor;

            _nameBoard.AddChild(editor);
            target.Visible = false;
            editor.GrabFocus();
            editor.CaretColumn = editor.Text.Length;
        }

        private void CommitCardEditor()
        {
            if (_cardEditor == null)
            {
                return;
            }

            var editor = _cardEditor;
            var value = editor.Text;
            var apply = _cardEditorApply;
            var target = _cardEditorTarget;

            _cardEditor = null;
            _cardEditorApply = null;
            _cardEditorTarget = null;

            apply?.Invoke(value);
            if (target != null)
            {
                target.Text = value;
                target.Visible = true;
            }

            editor.QueueFree();
        }

        /// <summary>打开本地图片选择器设置头像。</summary>
        private void OpenAvatarDialog()
        {
            if (_avatarDialog == null)
            {
                _avatarDialog = new FileDialog
                {
                    FileMode = FileDialog.FileModeEnum.OpenFile,
                    Access = FileDialog.AccessEnum.Filesystem,
                    UseNativeDialog = true,
                    Title = "选择头像图片",
                    Filters = new[] { "*.png ; PNG", "*.jpg, *.jpeg ; JPEG", "*.webp ; WebP" },
                };
                _avatarDialog.FileSelected += OnAvatarSelected;
                AddChild(_avatarDialog);
            }

            _avatarDialog.PopupCentered(new Vector2I(900, 600));
        }

        private void OnAvatarSelected(string path)
        {
            var image = new Image();
            if (image.Load(path) != Error.Ok)
            {
                return;
            }

            CirnoSnowParty.Core.GameState.Instance?.SetAvatarPath(path);
            RefreshAvatar();
        }

        private void RefreshAvatar()
        {
            if (_avatarImage == null || _avatarHint == null)
            {
                return;
            }

            var path = CirnoSnowParty.Core.GameState.Instance?.AvatarPath;
            if (string.IsNullOrEmpty(path))
            {
                _avatarImage.Visible = false;
                _avatarHint.Visible = true;
                return;
            }

            var image = new Image();
            if (image.Load(path) != Error.Ok)
            {
                _avatarImage.Visible = false;
                _avatarHint.Visible = true;
                return;
            }

            // 居中裁成正方形，保证进入固定圆形时不拉伸、不变形
            var side = Mathf.Min(image.GetWidth(), image.GetHeight());
            var offset = new Vector2I((image.GetWidth() - side) / 2, (image.GetHeight() - side) / 2);
            var square = image.GetRegion(new Rect2I(offset, new Vector2I(side, side)));

            _avatarImage.Texture = ImageTexture.CreateFromImage(square);
            _avatarImage.Visible = true;
            _avatarHint.Visible = false;
        }

        /// <summary>点击右缘拉手：名片板从屏幕右侧滑出 / 收回。</summary>
        private void ToggleNameBoard()
        {
            if (_nameBoard == null)
            {
                return;
            }

            _nameBoardOpen = !_nameBoardOpen;

            var openX = 1920f - _nameBoard.Size.X - 8f;
            var closedX = 1920f + 4f;
            var target = new Vector2(_nameBoardOpen ? openX : closedX, _nameBoard.Position.Y);

            var tween = CreateTween();
            tween.TweenProperty(_nameBoard, "position", target, 0.38f)
                .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);

            if (!_nameBoardOpen)
            {
                if (_nameEditor != null)
                {
                    CommitNameEditor();
                }

                CommitCardEditor();
            }
        }

        private static string PlayerName()
        {
            return CirnoSnowParty.Core.GameState.Instance?.PlayerName ?? "无名妖怪";
        }

        private static Panel MakeRoundedPanel(Color fill, int radius, int borderWidth, Color borderColor)
        {
            var style = new StyleBoxFlat
            {
                BgColor = fill,
                BorderColor = borderColor,
                CornerRadiusTopLeft = radius,
                CornerRadiusTopRight = radius,
                CornerRadiusBottomLeft = radius,
                CornerRadiusBottomRight = radius,
            };

            if (borderWidth > 0)
            {
                style.BorderWidthLeft = borderWidth;
                style.BorderWidthTop = borderWidth;
                style.BorderWidthRight = borderWidth;
                style.BorderWidthBottom = borderWidth;
            }

            var panel = new Panel
            {
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Size = new Vector2(312f, 64f),
            };
            panel.AddThemeStyleboxOverride("panel", style);
            return panel;
        }

        private void OpenNameEditor()
        {
            if (_namePlateButton == null)
            {
                return;
            }

            if (_nameEditor != null)
            {
                _nameEditor.GrabFocus();
                _nameEditor.CaretColumn = _nameEditor.Text.Length;
                return;
            }

            // 直接在名牌内部编辑：透明输入框覆盖内层白色区域，视觉上仍是同一个名牌
            var editor = new LineEdit
            {
                Text = PlayerName(),
                Position = new Vector2(8f, 8f),
                Size = new Vector2(_namePlateButton.Size.X - 16f, _namePlateButton.Size.Y - 16f),
                Alignment = HorizontalAlignment.Center,
                MaxLength = 16,
                Flat = true,
                SelectAllOnFocus = false,
            };
            editor.AddThemeFontSizeOverride("font_size", 24);
            editor.AddThemeColorOverride("font_color", new Color(0.12f, 0.28f, 0.46f));
            editor.AddThemeColorOverride("caret_color", new Color(0.20f, 0.40f, 0.62f));
            editor.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
            editor.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            editor.AddThemeStyleboxOverride("read_only", new StyleBoxEmpty());
            editor.Modulate = new Color(1f, 1f, 1f, 0f);

            editor.TextSubmitted += _ => CommitNameEditor();
            editor.FocusExited += CommitNameEditor;

            _nameEditor = editor;
            _namePlateButton.AddChild(editor);

            if (_nameLabel != null)
            {
                _nameLabel.Visible = false;
            }

            // 淡入编辑框，避免突兀切换
            CreateTween().TweenProperty(editor, "modulate:a", 1f, 0.12f);
            editor.GrabFocus();
            editor.CaretColumn = editor.Text.Length;
        }

        private void CommitNameEditor()
        {
            if (_nameEditor == null)
            {
                return;
            }

            var value = _nameEditor.Text;
            var editor = _nameEditor;
            _nameEditor = null;

            if (CirnoSnowParty.Core.GameState.Instance != null)
            {
                CirnoSnowParty.Core.GameState.Instance.PlayerName = value;
            }

            if (_nameLabel != null)
            {
                _nameLabel.Text = PlayerName();
                _nameLabel.Visible = true;
                _nameLabel.Modulate = new Color(1f, 1f, 1f, 0f);
                CreateTween().TweenProperty(_nameLabel, "modulate:a", 1f, 0.15f);
            }

            // 编辑框淡出后释放
            var fade = CreateTween();
            fade.TweenProperty(editor, "modulate:a", 0f, 0.1f);
            fade.TweenCallback(Callable.From(() => editor.QueueFree()));
        }

        public void OnStartPressed()
        {
            GoTo(Screen.Select);
        }



        /// <summary>点击 3D 预览区域里的角色时让其跳一下。</summary>
        private void HookWorldClick()
        {
            // 让覆盖在 3D 之上的全屏层不拦截鼠标（按钮本身仍可点）
            foreach (var layerName in new[] { "MenuLayer", "SelectLayer", "WeaponLayer", "ModeLayer", "SelectLayer/SpellConfigPanel" })
            {
                if (GetNodeOrNull<Control>(layerName) is { } layer)
                {
                    layer.MouseFilter = Control.MouseFilterEnum.Ignore;
                }

                if (GetNodeOrNull<Control>($"{layerName}/Dim") is { } dim)
                {
                    dim.MouseFilter = Control.MouseFilterEnum.Ignore;
                }
            }

            if (GetNodeOrNull<Control>("MenuLayer/Shade") is { } shade)
            {
                shade.MouseFilter = Control.MouseFilterEnum.Ignore;
            }
        }

        public override void _Input(InputEvent @event)
        {
            if (@event is InputEventKey keyEvent
                && keyEvent.Pressed
                && !keyEvent.Echo
                && keyEvent.IsActionPressed("switchSpell")
                && RotateVisibleSpellWheel())
            {
                return;
            }

            if (HandleSpellPanelInput(@event))
            {
                return;
            }

            if (HandleYinClickInput(@event))
            {
                return;
            }

            if (@event is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                return;
            }

            var world = GetNodeOrNull<SubViewportContainer>("World");
            var viewport = world?.GetNodeOrNull<SubViewport>("SubViewport");
            if (world == null || viewport == null || !world.Visible)
            {
                return;
            }

            // 鼠标落在按钮/滑块/下拉框等交互控件上时，交给 UI 处理
            var hovered = GetViewport().GuiGetHoveredControl();

            if (IsOverInteractiveControl(hovered))
            {
                return;
            }

            // 用控件自身的局部坐标（自动处理拉伸与缩放）
            var local = world.GetLocalMousePosition();
            if (!new Rect2(Vector2.Zero, world.Size).HasPoint(local))
            {
                return;
            }

            var scale = viewport.Size / world.Size;
            var point = local * scale;


            var showroom = viewport.GetNodeOrNull<CirnoSnowParty.Gameplay.Showroom>("Stage");
            if (showroom != null && showroom.TryClickJump(point))
            {
                GetViewport().SetInputAsHandled();
            }
        }

        /// <summary>鼠标是否落在可交互控件（按钮、滑块等）上。</summary>
        private static bool IsOverInteractiveControl(Control hovered)
        {
            var node = hovered;
            while (node != null)
            {
                if (node is BaseButton or Range)
                {
                    return true;
                }

                node = node.GetParent() as Control;
            }

            return false;
        }

        /// <summary>为面板内所有按钮挂上主菜单同款果冻动效（含音效）。</summary>
        private void HookAllButtons(Control root)
        {
            if (root == null)
            {
                return;
            }

            foreach (var node in root.FindChildren("*", "BaseButton", true, false))
            {
                if (node is BaseButton button)
                {
                    HookMenuButton(button);
                }
            }
        }

        private void HookMenuButton(BaseButton button)
        {
            if (button.HasMeta("_menuFx"))
            {
                return;
            }

            button.SetMeta("_menuFx", true);

            // 符卡卡片排得很近，不能套用普通按钮 1.2 倍 + 倾斜的悬停效果，
            // 否则鼠标移上去时卡片会放大压住旁边卡片，和编辑器预览不一致。
            var isSpellCard = button is TextureButton
                && button.GetParent()?.Name.ToString() == "SpellList";
            var isSpellWheel = button.Name.ToString() == "SpellConfigWheel";
            var allowTilt = !isSpellCard && !isSpellWheel;
            // 选择层符卡轮盘本身已经放大，悬停时只轻微放大，避免压到左侧 UI。
            var hoverScale = isSpellCard ? 1.04f : (isSpellWheel ? 1.08f : 1.2f);
            var hoverDuration = isSpellCard ? 0.12f : 0.2f;

            var restScale = button.Scale;
            var restRotation = button.RotationDegrees;
            Tween scaleTween = null;
            Tween tiltTween = null;

            void SyncPivot() => button.PivotOffset = button.Size / 2f;
            SyncPivot();
            button.Resized += SyncPivot;

            void Scale(Vector2 target, float duration, Tween.TransitionType trans)
            {
                SyncPivot();
                scaleTween?.Kill();
                scaleTween = button.CreateTween().SetEase(Tween.EaseType.Out).SetTrans(trans);
                scaleTween.TweenProperty(button, "scale", target, duration);
            }

            void Tilt(float target, float duration, float delay = 0f)
            {
                tiltTween?.Kill();
                tiltTween = button.CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
                tiltTween.TweenProperty(button, "rotation_degrees", target, duration).SetDelay(delay);
            }

            button.MouseEntered += () =>
            {
                PlayMenuSound("res://gameAsset/audios/ui/ui_hover.ogg");
                Scale(restScale * hoverScale, hoverDuration, Tween.TransitionType.Back);
                if (allowTilt)
                {
                    var dir = GD.Randf() > 0.5f ? 1f : -1f;
                    Tilt(restRotation + dir * 5f, 0.1f);
                }
            };

            button.MouseExited += () =>
            {
                Scale(restScale, hoverDuration, Tween.TransitionType.Quad);
                if (allowTilt)
                {
                    Tilt(restRotation, 0.1f, 0.1f);
                }
            };

            button.ButtonDown += () =>
            {
                PlayMenuSound("res://gameAsset/audios/ui/ui_press.ogg");
                Scale(restScale * 0.95f, 0.08f, Tween.TransitionType.Quad);
            };

            button.ButtonUp += () => Scale(restScale * hoverScale, isSpellCard ? 0.12f : 0.15f, Tween.TransitionType.Back);
        }

        private AudioStreamPlayer _menuAudio;

        private void PlayMenuSound(string path)
        {
            var stream = GD.Load<AudioStream>(path);
            if (stream == null)
            {
                return;
            }

            if (_menuAudio == null)
            {
                _menuAudio = new AudioStreamPlayer { Bus = "SFX", VolumeDb = -6f };
                AddChild(_menuAudio);
            }

            _menuAudio.Stream = stream;
            _menuAudio.Play();
        }

        public void OnBackPressed()
        {
            GoTo(Screen.Menu);
        }

        public void OnQuitPressed()
        {
            CirnoSnowParty.Core.GameState.QuitGame();
        }

        public void OnSettingsPressed()
        {
            if (_settingsLayer == null)
            {
                return;
            }

            _settingsLayer.Visible = true;
            _settingsLayer.Modulate = new Color(1f, 1f, 1f, 0f);
            var tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
            tween.SetParallel(true);
            tween.TweenProperty(_settingsLayer, "modulate:a", 1f, 0.22f);

            var panel = _settingsLayer.GetNodeOrNull<Control>("Panel");
            if (panel != null)
            {
                panel.PivotOffset = panel.Size / 2f;
                panel.Scale = new Vector2(0.94f, 0.94f);
                tween.TweenProperty(panel, "scale", Vector2.One, 0.26f);
            }
        }

        public void OnSettingsBack()
        {
            if (_settingsLayer == null || !_settingsLayer.Visible)
            {
                return;
            }

            var tween = CreateTween().SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);
            tween.TweenProperty(_settingsLayer, "modulate:a", 0f, 0.2f);
            tween.TweenCallback(Callable.From(() =>
            {
                _settingsLayer.Visible = false;
                _settingsLayer.Modulate = Colors.White;
            }));
        }

        /// <summary>点击出发：弹出三选一模式面板。</summary>
        private static readonly (string id, string title, string desc, bool enabled)[] Modes =
        {
            ("training", "训练室", "熟悉手感与武器的地方。\n自由练习投掷、近战与蓄力。", true),
            ("knockout", "团队击晕赛", "分组对抗，把对手全部击晕即可获胜。\n讲究配合与集火时机。", false),
            ("ffa", "雪球乱斗", "各自为战的无差别雪球混战。\n站到最后的就是最强妖精。", true),
            ("capture", "据点雪仗", "争夺雪地上的据点，占领并守住它。\n推进与防守同样重要。", false),
        };

        private bool _modeCardsBuilt;
        private bool _modeAnimating;
        private Button _namePlateButton;
        private Label _nameLabel;
        private LineEdit _nameEditor;
        private Control _nameBoard;
        private Button _nameHandle;
        private bool _nameBoardOpen;
        private Control _joinDialog;
        private LineEdit _joinIpEdit;
        private LineEdit _joinPortEdit;
        private Label _joinStatus;
        private bool _joining;
        private bool _joinHooked;
        private Button _joinButton;
        private Vector2 _joinButtonHome;
        private Tween _joinTween;
        private VBoxContainer _joinRoomList;
        private Label _joinRoomHint;
        private bool _joinPanelHooked;
        private Button _joinRefreshButton;
        private Button _joinFilterButton;
        private PopupPanel _roomFilterPopup;
        private readonly System.Collections.Generic.HashSet<string> _selectedRoomModes = new();
        private readonly System.Collections.Generic.List<(string id, Button button)> _roomFilterOptions = new();

        private static readonly (string id, string title)[] RoomFilters =
        {
            ("all", "全部模式"),
            ("training", "训练室"),
            ("knockout", "团队击晕赛"),
            ("ffa", "雪球乱斗"),
            ("capture", "据点雪仗"),
        };
        private TextureRect _avatarImage;
        private Label _avatarHint;
        private FileDialog _avatarDialog;
        private LineEdit _cardEditor;
        private Label _cardEditorTarget;
        private System.Action<string> _cardEditorApply;

        /// <summary>点"出发"：收起角色面板，从底部依次弹出模式卡片。</summary>
        public void OnGoPressed()
        {
            if (_modeAnimating)
            {
                return;
            }

            var modeLayer = GetNodeOrNull<Control>("ModeLayer");
            if (modeLayer == null)
            {
                return;
            }

            _modeAnimating = true;
            SlidePanelTo(GetNodeOrNull<Control>("SelectLayer/Panel"), false, 0.28f);

            modeLayer.Visible = true;
            var dim = modeLayer.GetNodeOrNull<Control>("Dim");
            if (dim != null)
            {
                dim.Modulate = new Color(1f, 1f, 1f, 0f);
                CreateTween().TweenProperty(dim, "modulate:a", 1f, 0.25f);
            }

            EnsureModeCards();
            _modeAnimating = false;
            AnimateCards(true);
        }

        /// <summary>模式面板返回：卡片依次收起，再弹出角色面板。</summary>
        public void OnModeBack()
        {
            if (_modeAnimating)
            {
                return;
            }

            var modeLayer = GetNodeOrNull<Control>("ModeLayer");
            if (modeLayer == null)
            {
                return;
            }

            _modeAnimating = true;

            CloseNameBoardIfOpen();

            // 加入房间按钮跟着卡片一起向下收起
            AnimateJoinButton(false);

            // 确保底层是角色选择界面（从地图返回时可能状态未同步）
            if (_screen != Screen.Select)
            {
                _screen = Screen.Select;
                ApplyLayers();
            }

            SlidePanelTo(GetNodeOrNull<Control>("SelectLayer/Panel"), true, 0.32f);   // 立即弹出角色面板
            AnimateCards(false);
        }

        private void EnsureModeCards()
        {
            if (_modeCardsBuilt)
            {
                return;
            }

            var row = GetNodeOrNull<HBoxContainer>("ModeLayer/CardRow");
            if (row == null)
            {
                return;
            }

            foreach (var (id, title, desc, enabled) in Modes)
            {
                // wrapper 固定尺寸、由 HBox 排版；卡片在 wrapper 内部做纵向动画，横向永不变
                var wrapper = new Control
                {
                    Name = "Slot_" + id,
                    CustomMinimumSize = new Vector2(300, 520),
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };

                var card = new Button
                {
                    Name = "Mode_" + id,
                    Disabled = !enabled,
                    ClipContents = true,
                    CustomMinimumSize = new Vector2(300, 520),
                };

                var box = new VBoxContainer
                {
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    Alignment = BoxContainer.AlignmentMode.Center,
                };
                box.Position = new Vector2(24, 28);
                box.Size = new Vector2(252, 464);
                box.AddThemeConstantOverride("separation", 18);

                var titleLabel = new Label
                {
                    Text = title,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                titleLabel.AddThemeFontSizeOverride("font_size", 30);

                var descLabel = new Label
                {
                    Text = desc,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                };
                descLabel.AddThemeFontSizeOverride("font_size", 18);

                box.AddChild(new Control { CustomMinimumSize = new Vector2(0, 12), MouseFilter = Control.MouseFilterEnum.Ignore });
                box.AddChild(titleLabel);
                box.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore });
                box.AddChild(descLabel);
                card.AddChild(box);

                var modeId = id;
                card.Pressed += () => OnModeChosen(modeId);
                HookMenuButton(card);

                wrapper.AddChild(card);
                card.Size = new Vector2(300, 520);
                card.Position = Vector2.Zero;
                row.AddChild(wrapper);
            }

            _modeCardsBuilt = true;
        }

        /// <summary>卡片从屏幕底部依次弹出（左→右），返回时依次收起；只改纵向位置。</summary>
        private void AnimateCards(bool show)
        {
            var modeLayer = GetNodeOrNull<Control>("ModeLayer");
            var row = GetNodeOrNull<HBoxContainer>("ModeLayer/CardRow");
            if (row == null || modeLayer == null)
            {
                _modeAnimating = false;
                return;
            }

            var cards = new System.Collections.Generic.List<Control>();
            foreach (var slot in row.GetChildren())
            {
                if (slot is Control wrapper)
                {
                    foreach (var child in wrapper.GetChildren())
                    {
                        if (child is Control card)
                        {
                            cards.Add(card);
                        }
                    }
                }
            }

            if (cards.Count == 0)
            {
                _modeAnimating = false;
                return;
            }

            const float step = 0.09f;
            const float duration = 0.42f;
            const float fallDistance = 900f;   // 从屏幕底部之外升起

            for (var i = 0; i < cards.Count; i++)
            {
                var card = cards[i];
                var delay = show ? i * step : (cards.Count - 1 - i) * step;

                card.Modulate = new Color(1f, 1f, 1f, show ? 0f : 1f);
                card.Position = new Vector2(0f, show ? fallDistance : 0f);   // 横向恒为 0

                var tween = CreateTween().SetEase(Tween.EaseType.Out)
                    .SetTrans(show ? Tween.TransitionType.Quint : Tween.TransitionType.Quad)
                    .SetParallel(true);

                if (delay > 0f)
                {
                    tween.Pause();
                    var lead = CreateTween();
                    lead.TweenInterval(delay);
                    lead.TweenCallback(Callable.From(() => tween.Play()));
                }

                tween.TweenProperty(card, "position:y", show ? 0f : fallDistance, duration);
                tween.TweenProperty(card, "modulate:a", show ? 1f : 0f, duration * 0.75f);
            }

            var back = modeLayer.GetNodeOrNull<Control>("ModeBack");
            if (back != null)
            {
                back.Modulate = new Color(1f, 1f, 1f, show ? 0f : 1f);
                CreateTween().TweenProperty(back, "modulate:a", show ? 1f : 0f, 0.25f);
            }

            var dim = modeLayer.GetNodeOrNull<Control>("Dim");
            if (dim != null)
            {
                CreateTween().TweenProperty(dim, "modulate:a", show ? 1f : 0f, 0.3f);
            }

            var finish = CreateTween();
            finish.TweenInterval(cards.Count * step + duration);
            finish.TweenCallback(Callable.From(() =>
            {
                _modeAnimating = false;

                if (!show)
                {
                    foreach (var card in cards)
                    {
                        card.Position = Vector2.Zero;   // 复位，下次从同一位置开始
                    }

                    modeLayer.Visible = false;
                }
            }));
        }


        private void OnModeChosen(string id)
        {
            if (id == "training")
            {
                OnTrainingPressed();
                return;
            }

            // 非训练模式：进入幻想乡航拍地图选择
            if (CirnoSnowParty.Core.GameState.Instance != null)
            {
                CirnoSnowParty.Core.GameState.Instance.Mode = id;
            }

            var transition = CirnoSnowParty.Core.SceneTransition.Instance;
            if (transition == null)
            {
                transition = new CirnoSnowParty.Core.SceneTransition();
                GetTree().Root.AddChild(transition);
            }

            transition.Play("res://scenes/mapDroneView/mapSelect.tscn");
        }

        /// <summary>进入训练室（战斗原型）。</summary>
        public void OnTrainingPressed()
        {
            if (CirnoSnowParty.Core.GameState.Instance != null)
            {
                CirnoSnowParty.Core.GameState.Instance.Mode = "training";
            }

            // 进入训练室前播放雪覆盖转场
            var transition = CirnoSnowParty.Core.SceneTransition.Instance;
            if (transition == null)
            {
                transition = new CirnoSnowParty.Core.SceneTransition();
                GetTree().Root.AddChild(transition);
            }

            transition.Play("res://scenes/rooms/trainingRoom.tscn");
        }

        private static readonly (string id, string label, string texture)[] RangedWeapons =
        {
            ("snowball", "雪球", "ranged_snowball"),
            ("snowMissile", "冰锥弹", "ranged_snowMissile"),
            ("snowOfuda", "雪符", "ranged_snowOfuda"),
            ("frostRay", "冰冻射线", "ranged_frostRay"),
        };

        private static readonly (string id, string label, string texture)[] MeleeWeapons =
        {
            ("snowSword", "雪剑", "melee_snowSword"),
            ("snowKnife", "冰刃", "melee_snowKnife"),
        };

        private const int MaxSpellSlots = 6;
        private const string SpellHintDefault = "选择出战时携带的符卡（最多 6 张，可不携带）；拖动卡片调整位置，点击装备或取下。";

        private static readonly (string id, string label, string description)[] SpellOptions =
        {
            ("iceShardBurst", "冰晶爆发", "基础符卡，消耗 2.00P。"),
            ("perfectFreeze", "完美冻结", "定身举手并向随机方向发射大量彩色雪球，消耗 3.00P。"),
        };

        /// <summary>打开选择面板：kind = "ranged" / "melee" / "smallUltimate" / "bigUltimate"。</summary>
        public void OpenWeaponPanel(string kind)
        {
            ResetYinHoverPose();
            var layer = GetNodeOrNull<Control>("WeaponLayer");
            var list = layer?.GetNodeOrNull<VBoxContainer>("%WeaponList");
            if (layer == null || list == null)
            {
                return;
            }

            foreach (var child in list.GetChildren())
            {
                child.QueueFree();
            }

            var title = layer.GetNodeOrNull<Label>("Panel/Content/WeaponTitle");
            var state = GameState.Instance;
            var isUltimate = kind == "smallUltimate" || kind == "bigUltimate";
            if (title != null)
            {
                title.Text = kind switch
                {
                    "ranged" => "选择远程武器",
                    "melee" => "选择近战武器",
                    "smallUltimate" => "选择小必杀技",
                    "bigUltimate" => "选择大必杀技",
                    _ => "选择",
                };
            }

            if (isUltimate)
            {
                var slot = kind == "smallUltimate" ? UltimateSlot.Small : UltimateSlot.Big;
                var currentId = state == null
                    ? (slot == UltimateSlot.Small ? UltimateCatalog.DefaultSmallId : UltimateCatalog.DefaultBigId)
                    : UltimateCatalog.Normalize(slot == UltimateSlot.Small ? state.SmallUltimate : state.BigUltimate, slot);

                foreach (var definition in UltimateCatalog.ForSlot(slot))
                {
                    var row = new Button
                    {
                        Text = (definition.Id == currentId ? "★ " : "") + definition.DisplayName,
                        CustomMinimumSize = new Vector2(0, 76),
                        TooltipText = $"{definition.Description}\n消耗 {definition.ManaCost:0} 灵力",
                    };
                    var icon = GD.Load<Texture2D>(definition.IconPath);
                    if (icon != null)
                    {
                        row.Icon = icon;
                        row.ExpandIcon = false;
                    }

                    var capturedId = definition.Id;
                    var capturedSlot = slot;
                    row.Pressed += () =>
                    {
                        if (GameState.Instance != null)
                        {
                            if (capturedSlot == UltimateSlot.Small)
                            {
                                GameState.Instance.SmallUltimate = capturedId;
                            }
                            else
                            {
                                GameState.Instance.BigUltimate = capturedId;
                            }
                        }

                        RefreshUltimateCards();
                        CloseWeaponPanel();
                    };
                    list.AddChild(row);
                }
            }
            else
            {
                var options = kind == "ranged" ? RangedWeapons : MeleeWeapons;
                var current = state == null ? "" : (kind == "ranged" ? state.RangedWeapon : state.MeleeWeapon);

                foreach (var (id, label, texture) in options)
                {
                    var row = new Button { Text = (id == current ? "★ " : "") + label, CustomMinimumSize = new Vector2(0, 70) };
                    var icon = GD.Load<Texture2D>($"res://gameAsset/textures/ui/hud/yinyang/{texture}.png");
                    if (icon != null)
                    {
                        row.Icon = icon;
                        row.ExpandIcon = false;
                    }

                    var captured = id;
                    row.Pressed += () =>
                    {
                        if (GameState.Instance != null)
                        {
                            if (kind == "ranged")
                            {
                                GameState.Instance.RangedWeapon = captured;
                            }
                            else
                            {
                                GameState.Instance.MeleeWeapon = captured;
                            }
                        }

                        RefreshYin();
                        CloseWeaponPanel();
                    };

                    list.AddChild(row);
                }
            }

            // 主面板收起，子面板拉出
            SlidePanelTo(GetNodeOrNull<Control>("SelectLayer/Panel"), false, 0.3f);

            layer.Visible = true;
            layer.Modulate = new Color(1f, 1f, 1f, 0f);
            var tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            tween.TweenProperty(layer, "modulate:a", 1f, 0.2f);

            var panel = layer.GetNodeOrNull<Control>("Panel");
            if (panel != null)
            {
                panel.Position = PanelHome + new Vector2(ClosedOffsetX, 0f);
                CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quint)
                    .TweenProperty(panel, "position", PanelHome, 0.45f);
            }
        }

        public void OnWeaponBack()
        {
            CloseWeaponPanel();
        }

        private void CloseWeaponPanel()
        {
            var layer = GetNodeOrNull<Control>("WeaponLayer");
            if (layer == null)
            {
                return;
            }

            ClearSpellDragVisuals(false);
            var tween = CreateTween().SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Cubic);
            tween.TweenProperty(layer, "modulate:a", 0f, 0.18f);
            tween.TweenCallback(Callable.From(() =>
            {
                layer.Visible = false;
                layer.Modulate = Colors.White;
                SlidePanelTo(GetNodeOrNull<Control>("SelectLayer/Panel"), true, 0.4f);
            }));
        }

        private bool HandleYinClickInput(InputEvent @event)
        {
            if (_screen != Screen.Select || _selectLayer == null || !_selectLayer.Visible)
            {
                if (_yinHoverHalf >= 0 || _yinPressHalf >= 0)
                {
                    ResetYinHoverPose();
                }
                return false;
            }

            var spellLayer = GetNodeOrNull<Control>("SelectLayer/SpellConfigPanel");
            var weaponLayer = GetNodeOrNull<Control>("WeaponLayer");
            if ((spellLayer != null && spellLayer.Visible) || (weaponLayer != null && weaponLayer.Visible))
            {
                if (_yinHoverHalf >= 0 || _yinPressHalf >= 0)
                {
                    ResetYinHoverPose();
                }
                return false;
            }

            var point = GetGlobalMousePosition();
            if (@event is InputEventMouseMotion)
            {
                if (_yinPressHalf < 0)
                {
                    var hoverHalf = TryGetYinHalf(point, out var half) ? half : -1;
                    SetYinHoverHalf(hoverHalf);
                }
                return false;
            }

            if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
            {
                if (TryGetYinHalf(point, out var half))
                {
                    SetYinHoverHalf(half);
                    _yinPressHalf = half;
                    PressYinHalf(half);
                    return true;
                }

                return false;
            }

            if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false })
            {
                if (_yinPressHalf < 0)
                {
                    return false;
                }

                var pressedHalf = _yinPressHalf;
                _yinPressHalf = -1;
                var releaseHalf = TryGetYinHalf(point, out var half) ? half : -1;
                if (releaseHalf == pressedHalf)
                {
                    SetYinHoverHalf(-1);
                    if (pressedHalf == 0)
                    {
                        OnRangedYin();
                    }
                    else
                    {
                        OnMeleeYin();
                    }
                }
                else
                {
                    SetYinHoverHalf(releaseHalf);
                }

                return true;
            }

            return false;
        }

        private bool TryGetYinHalf(Vector2 point, out int half)
        {
            half = -1;
            var ranged = GetNodeOrNull<TextureButton>("%RangedYin");
            var melee = GetNodeOrNull<TextureButton>("%MeleeYin");
            if (ranged == null || melee == null)
            {
                return false;
            }

            // 按钮在悬停/按下时会缩放旋转，因此回到各自 128x128 贴图坐标再做 Alpha 命中。
            var rangedLocal = ranged.GetGlobalTransform().AffineInverse() * point;
            var meleeLocal = melee.GetGlobalTransform().AffineInverse() * point;
            var overRanged = TryGetYinMask(_rangedYinMask, rangedLocal, ranged.Size);
            var overMelee = TryGetYinMask(_meleeYinMask, meleeLocal, melee.Size);
            if (overRanged && !overMelee)
            {
                half = 0;
                return true;
            }

            if (overMelee && !overRanged)
            {
                half = 1;
                return true;
            }

            // 缩放/倾斜时两半可能重叠；优先保持当前悬停的半区，其次选绘制在上的近战半区。
            if (overRanged && overMelee)
            {
                half = _yinHoverHalf >= 0 ? _yinHoverHalf : 1;
                return true;
            }

            // 透明抗锯齿边缘：仍按所在半区的矩形命中，避免指针边缘闪烁。
            if (rangedLocal.X >= 0f && rangedLocal.Y >= 0f
                && rangedLocal.X < ranged.Size.X && rangedLocal.Y < ranged.Size.Y)
            {
                half = rangedLocal.X < ranged.Size.X * 0.5f ? 0 : 1;
                return true;
            }

            if (meleeLocal.X >= 0f && meleeLocal.Y >= 0f
                && meleeLocal.X < melee.Size.X && meleeLocal.Y < melee.Size.Y)
            {
                half = meleeLocal.X < melee.Size.X * 0.5f ? 0 : 1;
                return true;
            }

            return false;
        }

        private static bool TryGetYinMask(Bitmap mask, Vector2 local, Vector2 size)
        {
            if (mask == null || local.X < 0f || local.Y < 0f || local.X >= size.X || local.Y >= size.Y)
            {
                return false;
            }

            return mask.GetBitv(new Vector2I(Mathf.RoundToInt(local.X), Mathf.RoundToInt(local.Y)));
        }

        public void OnRangedYin()
        {
            OpenWeaponPanel("ranged");
        }

        public void OnMeleeYin()
        {
            OpenWeaponPanel("melee");
        }

        private void CaptureYinRestPose()
        {
            if (_yinRestPoseCaptured)
            {
                return;
            }

            var ranged = GetNodeOrNull<TextureButton>("%RangedYin");
            var melee = GetNodeOrNull<TextureButton>("%MeleeYin");
            if (ranged == null || melee == null)
            {
                return;
            }

            _yinRangedRestScale = ranged.Scale;
            _yinMeleeRestScale = melee.Scale;
            _yinRangedRestRotation = ranged.RotationDegrees;
            _yinMeleeRestRotation = melee.RotationDegrees;
            _yinRestPoseCaptured = true;
        }

        private TextureButton GetYinButton(int half)
        {
            return GetNodeOrNull<TextureButton>(half == 0 ? "%RangedYin" : "%MeleeYin");
        }

        private Vector2 GetYinRestScale(int half)
        {
            return half == 0 ? _yinRangedRestScale : _yinMeleeRestScale;
        }

        private float GetYinRestRotation(int half)
        {
            return half == 0 ? _yinRangedRestRotation : _yinMeleeRestRotation;
        }

        private void SetYinHoverHalf(int half)
        {
            if (_yinHoverHalf == half)
            {
                return;
            }

            var previous = _yinHoverHalf;
            _yinHoverHalf = half;
            if (!_yinRestPoseCaptured)
            {
                CaptureYinRestPose();
            }

            // 两个半阴阳玉是两个独立按钮，悬停/移出只作用于对应的那一个。
            if (previous >= 0)
            {
                AnimateYinHoverPose(previous, false);
            }

            if (half >= 0)
            {
                PlayMenuSound("res://gameAsset/audios/ui/ui_hover.ogg");
                AnimateYinHoverPose(half, true);
            }
        }

        private void AnimateYinHoverPose(int half, bool hovered)
        {
            if (hovered)
            {
                var direction = GD.Randf() > 0.5f ? 1f : -1f;
                TweenYinScale(
                    half,
                    GetYinRestScale(half) * YinHoverScaleFactor,
                    YinHoverDuration,
                    Tween.TransitionType.Back);
                TweenYinTilt(
                    half,
                    GetYinRestRotation(half) + direction * YinHoverTiltDegrees,
                    YinTiltDuration);
            }
            else
            {
                TweenYinScale(half, GetYinRestScale(half), YinHoverDuration, Tween.TransitionType.Quad);
                TweenYinTilt(half, GetYinRestRotation(half), YinTiltDuration, YinTiltDuration);
            }
        }

        private void PressYinHalf(int half)
        {
            if (!_yinRestPoseCaptured)
            {
                CaptureYinRestPose();
            }

            PlayMenuSound("res://gameAsset/audios/ui/ui_press.ogg");
            TweenYinScale(
                half,
                GetYinRestScale(half) * 0.95f,
                0.08f,
                Tween.TransitionType.Quad);
        }

        private void TweenYinScale(int half, Vector2 target, float duration, Tween.TransitionType transition)
        {
            var button = GetYinButton(half);
            if (button == null)
            {
                return;
            }

            var tween = half == 0 ? _yinRangedScaleTween : _yinMeleeScaleTween;
            tween?.Kill();
            button.PivotOffset = button.Size * 0.5f;
            tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(transition);
            tween.TweenProperty(button, "scale", target, duration);
            if (half == 0)
            {
                _yinRangedScaleTween = tween;
            }
            else
            {
                _yinMeleeScaleTween = tween;
            }
        }

        private void TweenYinTilt(int half, float target, float duration, float delay = 0f)
        {
            var button = GetYinButton(half);
            if (button == null)
            {
                return;
            }

            var tween = half == 0 ? _yinRangedTiltTween : _yinMeleeTiltTween;
            tween?.Kill();
            button.PivotOffset = button.Size * 0.5f;
            tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
            tween.TweenProperty(button, "rotation_degrees", target, duration).SetDelay(delay);
            if (half == 0)
            {
                _yinRangedTiltTween = tween;
            }
            else
            {
                _yinMeleeTiltTween = tween;
            }
        }

        private void ResetYinHoverPose()
        {
            _yinPressHalf = -1;
            _yinHoverHalf = -1;
            _yinRangedScaleTween?.Kill();
            _yinMeleeScaleTween?.Kill();
            _yinRangedTiltTween?.Kill();
            _yinMeleeTiltTween?.Kill();
            _yinRangedScaleTween = null;
            _yinMeleeScaleTween = null;
            _yinRangedTiltTween = null;
            _yinMeleeTiltTween = null;
            if (!_yinRestPoseCaptured)
            {
                CaptureYinRestPose();
            }

            var ranged = GetYinButton(0);
            if (ranged != null)
            {
                ranged.Scale = _yinRangedRestScale;
                ranged.RotationDegrees = _yinRangedRestRotation;
            }

            var melee = GetYinButton(1);
            if (melee != null)
            {
                melee.Scale = _yinMeleeRestScale;
                melee.RotationDegrees = _yinMeleeRestRotation;
            }
        }

        private void HookUltimateCards()
        {
            var small = GetNodeOrNull<TextureButton>("SelectLayer/Panel/Content/SmallUltimateCardButton");
            var big = GetNodeOrNull<TextureButton>("SelectLayer/Panel/Content/BigUltimateCardButton");
            if (small != null)
            {
                small.Pressed += () => OpenWeaponPanel("smallUltimate");
            }

            if (big != null)
            {
                big.Pressed += () => OpenWeaponPanel("bigUltimate");
            }
        }

        /// <summary>刷新小/大必杀技卡片（名称、图标、说明和当前选择）。</summary>
        private void RefreshUltimateCards()
        {
            var state = GameState.Instance;
            if (state == null)
            {
                return;
            }

            var smallId = UltimateCatalog.Normalize(state.SmallUltimate, UltimateSlot.Small);
            var bigId = UltimateCatalog.Normalize(state.BigUltimate, UltimateSlot.Big);
            state.SmallUltimate = smallId;
            state.BigUltimate = bigId;

            ApplyUltimateCard(
                GetNodeOrNull<TextureButton>("SelectLayer/Panel/Content/SmallUltimateCardButton"),
                UltimateCatalog.Get(smallId));
            ApplyUltimateCard(
                GetNodeOrNull<TextureButton>("SelectLayer/Panel/Content/BigUltimateCardButton"),
                UltimateCatalog.Get(bigId));
        }

        private static void ApplyUltimateCard(TextureButton? button, UltimateDefinition? definition)
        {
            if (button == null || definition == null)
            {
                return;
            }

            if (button.GetNodeOrNull<Label>("CardTitle") is { } title)
            {
                title.Text = definition.Slot == UltimateSlot.Small ? "小必杀技" : "大必杀技";
            }

            if (button.GetNodeOrNull<Label>("CardName") is { } name)
            {
                name.Text = definition.DisplayName;
            }

            if (button.GetNodeOrNull<TextureRect>("CardIcon") is { } icon)
            {
                var texture = GD.Load<Texture2D>(definition.IconPath);
                if (texture != null)
                {
                    icon.Texture = texture;
                }

                icon.Modulate = Colors.White;
            }

            button.TooltipText = $"{definition.DisplayName}\n{definition.Description}\n消耗 {definition.ManaCost:0} 灵力\n点击更换";
        }

        /// <summary>根据当前装备刷新两枚阴阳玉贴图。</summary>
        private void RefreshYin()
        {
            var state = CirnoSnowParty.Core.GameState.Instance;
            if (state == null)
            {
                return;
            }

            var ranged = GetNodeOrNull<TextureButton>("%RangedYin");
            var melee = GetNodeOrNull<TextureButton>("%MeleeYin");
            if (ranged != null)
            {
                _rangedYinMask = ApplyYinTexture(ranged, GD.Load<Texture2D>($"res://gameAsset/textures/ui/hud/yinyang/ranged_{state.RangedWeapon}.png"));
            }

            if (melee != null)
            {
                _meleeYinMask = ApplyYinTexture(melee, GD.Load<Texture2D>($"res://gameAsset/textures/ui/hud/yinyang/melee_{state.MeleeWeapon}.png"));
            }
        }

        /// <summary>将一个半阴阳玉贴图放进拼合按钮，并返回用于判断点击半区的 Alpha 遮罩。</summary>
        private static Bitmap ApplyYinTexture(TextureButton target, Texture2D texture)
        {
            if (target == null || texture == null)
            {
                return null;
            }

            target.TextureNormal = texture;
            var image = texture.GetImage();
            if (image == null)
            {
                return null;
            }

            if (image.IsCompressed())
            {
                image.Decompress();
            }

            var mask = new Bitmap();
            mask.CreateFromImageAlpha(image, 0.1f);
            return mask;
        }

        // ---------------------------------------------------------------- 符卡轮盘配置

        private static string SpellDisplayName(string id) => id switch
        {
            "iceShardBurst" => "冰晶爆发",
            "perfectFreeze" => "完美冻结",
            "none" => "未装备",
            _ => id,
        };

        public void OnSpellConfigPressed()
        {
            OpenSpellPanel();
        }

        public void OnSpellBack()
        {
            CloseSpellPanel();
        }

        private Control GetSpellConfigWheelSpinRoot()
        {
            return GetNodeOrNull<Control>(
                "SelectLayer/SpellConfigPanel/Panel/Content/SpellWheelRow/WheelPreview");
        }

        private TextureButton GetSelectSpellWheel()
        {
            return GetNodeOrNull<TextureButton>(
                "SelectLayer/Panel/Content/SpellWheelHolder/SpellConfigWheel");
        }

        private Control GetSpellConfigWheelCenterIcon()
        {
            return GetNodeOrNull<Control>(
                "SelectLayer/SpellConfigPanel/Panel/Content/SpellWheelRow/WheelPreview/WheelCenterIcon");
        }

        private Control GetSelectSpellWheelCenterIcon()
        {
            return GetNodeOrNull<Control>(
                "SelectLayer/Panel/Content/SpellWheelHolder/SpellConfigWheel/WheelCenterIcon");
        }

        private Control GetSelectSpellWheelCardNode(int index)
        {
            return GetNodeOrNull<Control>(
                $"SelectLayer/Panel/Content/SpellWheelHolder/SpellConfigWheel/CardSlot{index + 1}");
        }

        private static void PrepareCounterRotation(Control node)
        {
            if (node != null)
            {
                node.PivotOffset = node.Size * 0.5f;
            }
        }

        private void InitializeSpellConfigWheel()
        {
            var wheel = GetSpellConfigWheelSpinRoot();
            if (wheel == null)
            {
                return;
            }

            wheel.PivotOffset = wheel.Size * 0.5f;
            _spellConfigWheelTargetDegrees = wheel.RotationDegrees;
            PrepareCounterRotation(GetSpellConfigWheelCenterIcon());
            for (var i = 0; i < MaxSpellSlots; i++)
            {
                PrepareCounterRotation(GetSpellWheelSlotNode(i));
                PrepareCounterRotation(GetSpellDropPreviewNode(i));
            }

            SyncSpellWheelContentRotations();
        }

        private void InitializeSelectSpellWheel()
        {
            var wheel = GetSelectSpellWheel();
            if (wheel == null)
            {
                return;
            }

            wheel.PivotOffset = wheel.Size * 0.5f;
            _selectSpellWheelTargetDegrees = wheel.RotationDegrees;
            PrepareCounterRotation(GetSelectSpellWheelCenterIcon());
            for (var i = 0; i < MaxSpellSlots; i++)
            {
                PrepareCounterRotation(GetSelectSpellWheelCardNode(i));
            }

            SyncSpellWheelContentRotations();
        }

        private void SyncSpellWheelContentRotations()
        {
            // 轮盘盘面旋转，但符卡槽位保持正向；卡槽的位置随父节点绕中心转动。
            var configWheel = GetSpellConfigWheelSpinRoot();
            if (configWheel != null)
            {
                var angle = -configWheel.RotationDegrees;
                var centerIcon = GetSpellConfigWheelCenterIcon();
                if (centerIcon != null)
                {
                    centerIcon.RotationDegrees = angle;
                }

                for (var i = 0; i < MaxSpellSlots; i++)
                {
                    var card = GetSpellWheelSlotNode(i);
                    if (card != null)
                    {
                        card.RotationDegrees = angle;
                    }

                    var preview = GetSpellDropPreviewNode(i);
                    if (preview != null)
                    {
                        preview.RotationDegrees = angle;
                    }
                }
            }

            var selectWheel = GetSelectSpellWheel();
            if (selectWheel != null)
            {
                var angle = -selectWheel.RotationDegrees;
                var centerIcon = GetSelectSpellWheelCenterIcon();
                if (centerIcon != null)
                {
                    centerIcon.RotationDegrees = angle;
                }

                for (var i = 0; i < MaxSpellSlots; i++)
                {
                    var card = GetSelectSpellWheelCardNode(i);
                    if (card != null)
                    {
                        card.RotationDegrees = angle;
                    }
                }
            }
        }

        private bool RotateVisibleSpellWheel()
        {
            var configLayer = GetNodeOrNull<Control>("SelectLayer/SpellConfigPanel");
            if (configLayer != null && configLayer.Visible)
            {
                return RotateSpellConfigWheel();
            }

            return RotateSelectSpellWheel();
        }

        private bool RotateSpellConfigWheel()
        {
            var layer = GetNodeOrNull<Control>("SelectLayer/SpellConfigPanel");
            var wheel = GetSpellConfigWheelSpinRoot();
            if (layer == null || !layer.Visible || wheel == null
                || _spellDragActive || _spellDragKind != SpellDragKind.None)
            {
                return false;
            }

            _spellConfigWheelTargetDegrees += SpellWheelAnimation.SlotDegrees;
            var remaining = Mathf.Abs(_spellConfigWheelTargetDegrees - wheel.RotationDegrees);
            _spellConfigWheelTween = SpellWheelAnimation.Play(
                wheel,
                _spellConfigWheelTween,
                _spellConfigWheelTargetDegrees,
                SpellWheelAnimation.TurnDuration(remaining));
            return true;
        }

        private bool RotateSelectSpellWheel()
        {
            if (_screen != Screen.Select || _selectLayer == null || !_selectLayer.Visible)
            {
                return false;
            }

            var weaponLayer = GetNodeOrNull<Control>("WeaponLayer");
            if ((weaponLayer != null && weaponLayer.Visible)
                || (_settingsLayer != null && _settingsLayer.Visible))
            {
                return false;
            }

            var wheel = GetSelectSpellWheel();
            if (wheel == null)
            {
                return false;
            }

            _selectSpellWheelTargetDegrees += SpellWheelAnimation.SlotDegrees;
            var remaining = Mathf.Abs(_selectSpellWheelTargetDegrees - wheel.RotationDegrees);
            _selectSpellWheelTween = SpellWheelAnimation.Play(
                wheel,
                _selectSpellWheelTween,
                _selectSpellWheelTargetDegrees,
                SpellWheelAnimation.TurnDuration(remaining));
            return true;
        }

        private void OpenSpellPanel()
        {
            var layer = GetNodeOrNull<Control>("SelectLayer/SpellConfigPanel");
            if (layer == null)
            {
                return;
            }

            ClearSpellDragVisuals(false);
            RefreshSpellPanel();
            SlidePanelTo(GetNodeOrNull<Control>("SelectLayer/Panel"), false, 0.3f);
            layer.Visible = true;
            layer.Modulate = new Color(1f, 1f, 1f, 0f);
            var tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            tween.TweenProperty(layer, "modulate:a", 1f, 0.2f);

            var panel = layer.GetNodeOrNull<Control>("Panel");
            if (panel != null)
            {
                panel.Position = PanelHome + new Vector2(ClosedOffsetX, 0f);
                CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quint)
                    .TweenProperty(panel, "position", PanelHome, 0.45f);
            }
        }

        private void CloseSpellPanel()
        {
            var layer = GetNodeOrNull<Control>("SelectLayer/SpellConfigPanel");
            if (layer == null)
            {
                return;
            }

            var tween = CreateTween().SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Cubic);
            tween.TweenProperty(layer, "modulate:a", 0f, 0.18f);
            tween.TweenCallback(Callable.From(() =>
            {
                layer.Visible = false;
                layer.Modulate = Colors.White;
                SlidePanelTo(GetNodeOrNull<Control>("SelectLayer/Panel"), true, 0.4f);
            }));
        }

        private void RefreshSpellPanel()
        {
            var state = CirnoSnowParty.Core.GameState.Instance;
            var slots = state != null ? EnsureSpellSlots(state) : new string[MaxSpellSlots];
            SetSpellHint(SpellHintDefault);

            var slotsControl = GetNodeOrNull<Control>("%SpellWheelSlots");
            UpdateSpellWheelSlots(slotsControl, slots);

            // 角色选择界面上的轮盘配置按钮：直接显示当前已携带符卡。
            var selectWheel = GetNodeOrNull<TextureButton>("SelectLayer/Panel/Content/SpellWheelHolder/SpellConfigWheel");
            if (selectWheel != null)
            {
                UpdateSpellWheelSlots(selectWheel, slots);
                var spellNames = new System.Collections.Generic.List<string>();
                foreach (var id in slots)
                {
                    if (!string.IsNullOrEmpty(id))
                    {
                        spellNames.Add(SpellDisplayName(id));
                    }
                }

                selectWheel.TooltipText = spellNames.Count > 0
                    ? $"符卡轮盘配置：{string.Join(" / ", spellNames)}"
                    : "符卡轮盘配置：未携带符卡";
            }

            var list = GetNodeOrNull<GridContainer>("%SpellList");
            if (list != null)
            {
                foreach (var option in SpellOptions)
                {
                    var cardButton = list.GetNodeOrNull<TextureButton>($"Card_{option.id}");
                    if (cardButton == null)
                    {
                        continue;
                    }

                    var equipped = System.Array.IndexOf(slots, option.id) >= 0;
                    SetSpellControlAlpha(cardButton, 1f);
                    cardButton.Visible = !equipped;
                    cardButton.TooltipText = option.description;
                    var costLabel = cardButton.GetNodeOrNull<Label>("Cost");
                    if (costLabel != null)
                    {
                        costLabel.Text = $"{PlayerController.GetSpellPowerCost(option.id):0.00}P";
                    }

                    var mark = cardButton.GetNodeOrNull<Label>("Star");
                    if (mark != null)
                    {
                        mark.Visible = equipped;
                    }
                }
            }
        }

        private static string[] EnsureSpellSlots(CirnoSnowParty.Core.GameState state)
        {
            var slots = state.SpellSlots;
            if (slots != null && slots.Length == MaxSpellSlots)
            {
                return slots;
            }

            var normalized = new string[MaxSpellSlots];
            var compact = state.Spells ?? System.Array.Empty<string>();
            for (var i = 0; i < MaxSpellSlots && i < compact.Length; i++)
            {
                normalized[i] = compact[i] ?? string.Empty;
            }

            state.SpellSlots = normalized;
            return normalized;
        }

        private static void CommitSpellSlots(CirnoSnowParty.Core.GameState state, string[] slots)
        {
            var stored = new string[MaxSpellSlots];
            var compact = new System.Collections.Generic.List<string>();
            for (var i = 0; i < MaxSpellSlots; i++)
            {
                var id = i < slots.Length ? (slots[i] ?? string.Empty) : string.Empty;
                stored[i] = id;
                if (!string.IsNullOrEmpty(id))
                {
                    compact.Add(id);
                }
            }

            state.SpellSlots = stored;
            state.Spells = compact.ToArray();
        }

        private static int FindSpellSlot(string[] slots, string id)
        {
            if (slots == null)
            {
                return -1;
            }

            for (var i = 0; i < slots.Length && i < MaxSpellSlots; i++)
            {
                if (slots[i] == id)
                {
                    return i;
                }
            }

            return -1;
        }

        private static int FindFirstEmptySpellSlot(string[] slots)
        {
            if (slots == null)
            {
                return 0;
            }

            for (var i = 0; i < MaxSpellSlots; i++)
            {
                if (i >= slots.Length || string.IsNullOrEmpty(slots[i]))
                {
                    return i;
                }
            }

            return -1;
        }

        private void ClickSpellCard(string id)
        {
            var state = CirnoSnowParty.Core.GameState.Instance;
            if (state == null || string.IsNullOrEmpty(id))
            {
                return;
            }

            var slots = EnsureSpellSlots(state);
            var existing = FindSpellSlot(slots, id);
            if (existing >= 0)
            {
                RemoveSpellAtSlot(existing);
                return;
            }

            var empty = FindFirstEmptySpellSlot(slots);
            if (empty < 0)
            {
                SetSpellHint($"最多携带 {MaxSpellSlots} 张符卡。");
                return;
            }

            var from = GetAvailableCardCenter(id);
            var listSnapshot = CaptureVisibleSpellListCardCenters();
            var working = (string[])slots.Clone();
            working[empty] = id;
            CommitSpellSlots(state, working);
            RefreshSpellPanel();
            BeginSpellListReflow(listSnapshot);

            var target = GetSpellWheelSlotNode(empty);
            if (target != null)
            {
                SetSpellControlAlpha(target, 0f);
            }

            var ghost = CreateSpellGhost(id, from, 1f);
            if (ghost == null)
            {
                SetSpellControlAlpha(target, 1f);
                PulseSpellSlot(empty);
                return;
            }

            var targetScale = GetSpellGhostScaleForControl(ghost, target, 0.58f);
            AnimateSpellGhostToWheelSlot(ghost, empty, targetScale, () =>
            {
                SetSpellControlAlpha(target, 1f);
                PulseSpellSlot(empty);
            });
        }

        private async void RemoveSpellAtSlot(int slotIndex, Control ghost = null)
        {
            var state = CirnoSnowParty.Core.GameState.Instance;
            if (state == null || slotIndex < 0 || slotIndex >= MaxSpellSlots)
            {
                return;
            }

            var slots = EnsureSpellSlots(state);
            var id = slotIndex < slots.Length ? slots[slotIndex] : string.Empty;
            if (string.IsNullOrEmpty(id))
            {
                return;
            }

            var source = GetSpellWheelSlotNode(slotIndex);
            var from = GetSpellSlotCenter(slotIndex);
            var listSnapshot = CaptureVisibleSpellListCardCenters();
            var working = (string[])slots.Clone();
            working[slotIndex] = string.Empty;
            CommitSpellSlots(state, working);
            RefreshSpellPanel();

            var target = GetAvailableCardNode(id);
            if (target != null)
            {
                SetSpellControlAlpha(target, 0f);
            }

            BeginSpellListReflow(listSnapshot);

            if (ghost == null || !IsInstanceValid(ghost))
            {
                ghost = CreateSpellGhost(id, from, 1f);
                if (ghost != null && source != null)
                {
                    ghost.Scale = Vector2.One * GetSpellGhostScaleForControl(ghost, source, 0.58f);
                }
            }

            if (ghost == null || target == null)
            {
                SetSpellControlAlpha(target, 1f);
                FinishSpellGhost(ghost);
                return;
            }

            // 等列表布局稳定后再确定目标位置，落位后不会再跳。
            await WaitForSpellListLayoutAsync();
            if (!IsInstanceValid(ghost) || !IsInstanceValid(target))
            {
                SetSpellControlAlpha(target, 1f);
                return;
            }

            var to = target.GetGlobalRect().GetCenter();
            var targetScale = GetSpellGhostScaleForControl(ghost, target, 1f);
            AnimateSpellGhostToCenter(ghost, to, targetScale, () => SetSpellControlAlpha(target, 1f));
        }

        private void ApplySpellDrop(SpellDragKind kind, string cardId, int sourceSlot, int targetSlot, Control ghost)
        {
            var state = CirnoSnowParty.Core.GameState.Instance;
            if (state == null || targetSlot < 0 || targetSlot >= MaxSpellSlots)
            {
                FinishSpellGhost(ghost);
                return;
            }

            var slots = EnsureSpellSlots(state);
            var working = (string[])slots.Clone();
            var displacedId = string.Empty;
            var listSnapshot = kind == SpellDragKind.AvailableCard
                ? CaptureVisibleSpellListCardCenters()
                : null;

            if (kind == SpellDragKind.AvailableCard)
            {
                var existing = FindSpellSlot(working, cardId);
                if (existing == targetSlot)
                {
                    FinishSpellGhost(ghost);
                    return;
                }

                if (existing >= 0)
                {
                    var occupant = working[targetSlot] ?? string.Empty;
                    working[targetSlot] = cardId;
                    working[existing] = occupant;
                }
                else
                {
                    working[targetSlot] = cardId;
                }
            }
            else if (kind == SpellDragKind.EquippedSlot)
            {
                if (sourceSlot < 0 || sourceSlot >= MaxSpellSlots || sourceSlot == targetSlot)
                {
                    FinishSpellGhost(ghost);
                    return;
                }

                var moved = working[sourceSlot] ?? string.Empty;
                if (string.IsNullOrEmpty(moved))
                {
                    FinishSpellGhost(ghost);
                    return;
                }

                var occupant = working[targetSlot] ?? string.Empty;
                displacedId = occupant;
                working[targetSlot] = moved;
                working[sourceSlot] = occupant;
            }
            else
            {
                FinishSpellGhost(ghost);
                return;
            }

            CommitSpellSlots(state, working);
            RefreshSpellPanel();
            if (listSnapshot != null)
            {
                BeginSpellListReflow(listSnapshot);
            }

            var target = GetSpellWheelSlotNode(targetSlot);
            if (target != null)
            {
                SetSpellControlAlpha(target, 0f);
            }

            if (kind == SpellDragKind.EquippedSlot && !string.IsNullOrEmpty(displacedId)
                && sourceSlot >= 0 && sourceSlot < MaxSpellSlots)
            {
                var sourceControl = GetSpellWheelSlotNode(sourceSlot);
                if (sourceControl != null)
                {
                    SetSpellControlAlpha(sourceControl, 0f);
                    var swapGhost = CreateSpellGhost(displacedId, GetSpellSlotCenter(targetSlot), 1f);
                    if (swapGhost != null)
                    {
                        swapGhost.Name = $"SpellWheelSwapGhost_{displacedId}";
                        var swapScale = GetSpellGhostScaleForControl(swapGhost, sourceControl, 0.58f);
                        swapGhost.Scale = Vector2.One * swapScale;
                        AnimateSpellGhostToWheelSlot(swapGhost, sourceSlot, swapScale, () =>
                            SetSpellControlAlpha(sourceControl, 1f));
                    }
                    else
                    {
                        SetSpellControlAlpha(sourceControl, 1f);
                    }
                }
            }

            if (ghost == null || !IsInstanceValid(ghost))
            {
                SetSpellControlAlpha(target, 1f);
                PulseSpellSlot(targetSlot);
                return;
            }

            var targetScale = GetSpellGhostScaleForControl(ghost, target, 0.58f);
            AnimateSpellGhostToWheelSlot(ghost, targetSlot, targetScale, () =>
            {
                SetSpellControlAlpha(target, 1f);
                PulseSpellSlot(targetSlot);
            });
        }

        private bool HandleSpellPanelInput(InputEvent @event)
        {
            var panel = GetNodeOrNull<Control>("SelectLayer/SpellConfigPanel");
            if (panel == null || !panel.Visible)
            {
                return false;
            }

            var point = GetGlobalMousePosition();
            if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
            {
                if (_spellDragKind != SpellDragKind.None)
                {
                    ClearSpellDragVisuals(false);
                }

                if (TryGetSpellDragSource(point, out var kind, out var id, out var slot))
                {
                    _spellDragKind = kind;
                    _spellDragCardId = id;
                    _spellDragSlot = slot;
                    _spellDragStartPoint = point;
                    _spellDragActive = false;
                    return true;
                }

                return false;
            }

            if (@event is InputEventMouseMotion)
            {
                if (_spellDragKind == SpellDragKind.None)
                {
                    return false;
                }

                if (!_spellDragActive)
                {
                    if (point.DistanceTo(_spellDragStartPoint) >= SpellDragThreshold)
                    {
                        BeginSpellDrag(point);
                    }
                }
                else
                {
                    UpdateSpellDrag(point);
                }

                return true;
            }

            if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false })
            {
                if (_spellDragKind == SpellDragKind.None)
                {
                    return false;
                }

                var kind = _spellDragKind;
                var id = _spellDragCardId;
                var slot = _spellDragSlot;
                var wasDragging = _spellDragActive;
                if (wasDragging)
                {
                    var target = GetSpellDropSlot(point);
                    var ghost = _spellDragGhost;
                    var staysInSourceSlot = kind == SpellDragKind.EquippedSlot && target == slot;
                    var returnsToSpellList = kind == SpellDragKind.EquippedSlot
                        && target < 0 && IsSpellListReturnDropAreaHit(point);
                    if (target >= 0 && !staysInSourceSlot)
                    {
                        ClearSpellDragVisuals(true);
                        ApplySpellDrop(kind, id, slot, target, ghost);
                    }
                    else if (returnsToSpellList)
                    {
                        // 只有拖入明确的放回区域才卸下。
                        ClearSpellDragVisuals(true);
                        RemoveSpellAtSlot(slot, ghost);
                    }
                    else
                    {
                        // 未落到其他槽位，也没有拖入放回区域：渐变回原槽位。
                        CancelSpellDrag();
                    }
                }
                else
                {
                    var stillOverSource = IsSpellSourceUnderPoint(kind, id, slot, point);
                    ClearSpellDragVisuals(false);
                    if (stillOverSource)
                    {
                        if (kind == SpellDragKind.AvailableCard)
                        {
                            ClickSpellCard(id);
                        }
                        else if (kind == SpellDragKind.EquippedSlot)
                        {
                            RemoveSpellAtSlot(slot);
                        }
                    }
                }

                return true;
            }

            return false;
        }

        private bool TryGetSpellDragSource(Vector2 point, out SpellDragKind kind, out string id, out int slot)
        {
            kind = SpellDragKind.None;
            id = string.Empty;
            slot = -1;
            var state = CirnoSnowParty.Core.GameState.Instance;
            if (state == null)
            {
                return false;
            }

            var slots = EnsureSpellSlots(state);
            var list = GetNodeOrNull<GridContainer>("%SpellList");
            if (list != null)
            {
                foreach (var option in SpellOptions)
                {
                    var card = list.GetNodeOrNull<TextureButton>($"Card_{option.id}");
                    if (card != null && card.IsVisibleInTree() && card.GetGlobalRect().HasPoint(point))
                    {
                        kind = SpellDragKind.AvailableCard;
                        id = option.id;
                        slot = FindSpellSlot(slots, id);
                        return true;
                    }
                }
            }

            for (var i = 0; i < MaxSpellSlots; i++)
            {
                if (i >= slots.Length || string.IsNullOrEmpty(slots[i]))
                {
                    continue;
                }

                var card = GetSpellWheelSlotNode(i);
                if (card != null && card.IsVisibleInTree() && IsSpellWheelSlotUnderPoint(card, point))
                {
                    kind = SpellDragKind.EquippedSlot;
                    id = slots[i];
                    slot = i;
                    return true;
                }
            }

            return false;
        }

        private int GetSpellDropSlot(Vector2 point)
        {
            for (var i = 0; i < MaxSpellSlots; i++)
            {
                var card = GetSpellWheelSlotNode(i);
                // 空轮盘槽没有显示卡片，但仍然可以接收拖放。
                if (card != null && IsSpellWheelSlotUnderPoint(card, point))
                {
                    return i;
                }
            }

            return -1;
        }

        private bool IsSpellSourceUnderPoint(SpellDragKind kind, string id, int slot, Vector2 point)
        {
            if (kind == SpellDragKind.AvailableCard)
            {
                var card = GetAvailableCardNode(id);
                return card != null && card.GetGlobalRect().HasPoint(point);
            }

            if (kind == SpellDragKind.EquippedSlot)
            {
                var card = GetSpellWheelSlotNode(slot);
                return card != null && card.IsVisibleInTree() && IsSpellWheelSlotUnderPoint(card, point);
            }

            return false;
        }

        private Control GetAvailableCardNode(string id)
        {
            var list = GetNodeOrNull<GridContainer>("%SpellList");
            return list?.GetNodeOrNull<TextureButton>($"Card_{id}");
        }

        private Control GetSpellWheelSlotNode(int index)
        {
            return GetNodeOrNull<Control>(
                $"SelectLayer/SpellConfigPanel/Panel/Content/SpellWheelRow/WheelPreview/SpellWheelSlots/CardSlot{index + 1}");
        }

        private Control GetSpellSourceControl(SpellDragKind kind, string id, int slot)
        {
            if (kind == SpellDragKind.AvailableCard)
            {
                return GetAvailableCardNode(id);
            }

            if (kind == SpellDragKind.EquippedSlot)
            {
                return GetSpellWheelSlotNode(slot);
            }

            return null;
        }

        private Vector2 GetSpellSlotCenter(int index)
        {
            var card = GetSpellWheelSlotNode(index);
            return card == null ? Vector2.Zero : card.GetGlobalTransform() * (card.Size * 0.5f);
        }

        private static bool IsSpellWheelSlotUnderPoint(Control card, Vector2 point)
        {
            if (card == null)
            {
                return false;
            }

            var local = card.GetGlobalTransform().AffineInverse() * point;
            return local.X >= 0f && local.Y >= 0f && local.X <= card.Size.X && local.Y <= card.Size.Y;
        }

        private Vector2 GetAvailableCardCenter(string id)
        {
            var card = GetAvailableCardNode(id);
            return card?.GetGlobalRect().GetCenter() ?? Vector2.Zero;
        }

        private Control GetSpellDragFocusMask()
        {
            return GetNodeOrNull<Control>("SelectLayer/SpellConfigPanel/DragFocusMask");
        }

        private void ShowSpellDragFocusMask(bool visible)
        {
            var mask = GetSpellDragFocusMask();
            if (mask == null)
            {
                return;
            }

            _spellDragFocusMaskFadeTween?.Kill();
            _spellDragFocusMaskFadeTween = null;

            if (!visible)
            {
                if (!mask.Visible)
                {
                    return;
                }

                var hideTween = CreateTween()
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
                _spellDragFocusMaskFadeTween = hideTween;
                hideTween.TweenProperty(mask, "modulate:a", 0f, 0.16f);
                hideTween.TweenCallback(Callable.From(() =>
                {
                    if (_spellDragFocusMaskFadeTween == hideTween)
                    {
                        mask.Visible = false;
                        _spellDragFocusMaskFadeTween = null;
                    }
                }));
                return;
            }

            var material = mask.Material as ShaderMaterial;
            if (material == null)
            {
                return;
            }

            var wheel = GetSpellConfigWheelSpinRoot();
            var title = GetNodeOrNull<Control>("SelectLayer/SpellConfigPanel/Panel/Content/SpellListTitle");
            var scroll = GetNodeOrNull<Control>("SelectLayer/SpellConfigPanel/Panel/Content/SpellScroll");
            var returnArea = GetSpellListReturnDropArea();
            var listRect = new Rect2();
            var hasListRect = false;
            foreach (var control in new[] { title, scroll, returnArea })
            {
                if (control == null)
                {
                    continue;
                }

                var rect = control.GetGlobalRect();
                listRect = hasListRect ? listRect.Merge(rect) : rect;
                hasListRect = true;
            }

            if (hasListRect)
            {
                listRect = listRect.Grow(14f);
            }

            var inverse = mask.GetGlobalTransform().AffineInverse();
            material.SetShaderParameter("canvas_size", mask.Size);
            if (wheel != null)
            {
                // wheel 是旋转节点（GetSpellConfigWheelSpinRoot），旋转后 GetGlobalRect 的矩形会平移，
                // 其中心不再等于轮盘视觉中心；用局部中心经全局变换求旋转中心，遮罩才能始终压在轮盘上。
                var wheelCenter = wheel.GetGlobalTransform() * (wheel.Size * 0.5f);
                material.SetShaderParameter("wheel_center", inverse * wheelCenter);
                material.SetShaderParameter("wheel_radius", Mathf.Min(wheel.Size.X, wheel.Size.Y) * 0.5f + 18f);
            }

            if (hasListRect)
            {
                material.SetShaderParameter("list_center", inverse * listRect.GetCenter());
                material.SetShaderParameter("list_size", listRect.Size);
            }

            var startAlpha = mask.Visible ? mask.Modulate.A : 0f;
            mask.Visible = true;
            mask.Modulate = new Color(1f, 1f, 1f, startAlpha);
            var showTween = CreateTween()
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            _spellDragFocusMaskFadeTween = showTween;
            showTween.TweenProperty(mask, "modulate:a", 1f, 0.18f);
        }

        private Control GetSpellListReturnDropArea()
        {
            return GetNodeOrNull<Control>(
                "SelectLayer/SpellConfigPanel/Panel/Content/SpellListReturnDropArea");
        }

        private Label GetSpellListReturnDropPrompt()
        {
            return GetNodeOrNull<Label>(
                "SelectLayer/SpellConfigPanel/Panel/Content/SpellListReturnDropArea/Prompt");
        }

        private void ShowSpellListReturnDropArea(bool visible, SpellDragKind kind)
        {
            var area = GetSpellListReturnDropArea();
            if (area == null)
            {
                return;
            }

            _spellListReturnFadeTween?.Kill();
            _spellListReturnFadeTween = null;

            if (!visible)
            {
                if (!area.Visible)
                {
                    return;
                }

                var hideTween = CreateTween()
                    .SetTrans(Tween.TransitionType.Quad)
                    .SetEase(Tween.EaseType.Out);
                _spellListReturnFadeTween = hideTween;
                hideTween.TweenProperty(area, "modulate:a", 0f, 0.14f);
                hideTween.TweenCallback(Callable.From(() =>
                {
                    if (_spellListReturnFadeTween == hideTween)
                    {
                        area.Visible = false;
                        _spellListReturnFadeTween = null;
                    }
                }));
                return;
            }

            area.Visible = true;
            area.Modulate = new Color(1f, 1f, 1f, 0f);

            var prompt = GetSpellListReturnDropPrompt();
            if (prompt != null)
            {
                prompt.Text = kind == SpellDragKind.EquippedSlot
                    ? "拖回此处卸下符卡\n松开鼠标即可放回待选列表"
                    : "拖回此处取消拖动\n松开鼠标即可回到待选列表";
            }

            var showTween = CreateTween()
                .SetTrans(Tween.TransitionType.Quad)
                .SetEase(Tween.EaseType.Out);
            _spellListReturnFadeTween = showTween;
            showTween.TweenProperty(area, "modulate:a", 1f, 0.18f);
        }

        private bool IsSpellListReturnDropAreaHit(Vector2 point)
        {
            var area = GetSpellListReturnDropArea();
            return area != null && area.Visible && area.GetGlobalRect().HasPoint(point);
        }

        private void SetSpellListReturnDropHighlight(bool highlighted)
        {
            var area = GetSpellListReturnDropArea();
            if (area == null)
            {
                return;
            }

            var current = area.Modulate;
            area.Modulate = highlighted
                ? new Color(0.78f, 0.94f, 1f, current.A)
                : new Color(1f, 1f, 1f, current.A);
        }

        private static void SetSpellControlAlpha(Control control, float alpha)
        {
            if (control == null || !IsInstanceValid(control))
            {
                return;
            }

            var color = control.Modulate;
            control.Modulate = new Color(color.R, color.G, color.B, alpha);
        }

        private static float GetSpellGhostScaleForControl(Control ghost, Control target, float fallback)
        {
            if (ghost == null || target == null
                || ghost.Size.X <= 0.01f || ghost.Size.Y <= 0.01f
                || target.Size.X <= 0.01f || target.Size.Y <= 0.01f)
            {
                return fallback;
            }

            return Mathf.Min(target.Size.X / ghost.Size.X, target.Size.Y / ghost.Size.Y);
        }

        private Dictionary<string, Vector2> CaptureVisibleSpellListCardCenters()
        {
            var centers = new Dictionary<string, Vector2>();
            foreach (var option in SpellOptions)
            {
                var card = GetAvailableCardNode(option.id);
                if (card != null && IsInstanceValid(card) && card.Visible && card.Modulate.A > 0.5f)
                {
                    centers[option.id] = card.GetGlobalRect().GetCenter();
                }
            }

            return centers;
        }

        private Dictionary<string, Vector2> CaptureSpellListLayoutCenters()
        {
            var centers = new Dictionary<string, Vector2>();
            foreach (var option in SpellOptions)
            {
                var card = GetAvailableCardNode(option.id);
                if (card != null && IsInstanceValid(card) && card.Visible)
                {
                    centers[option.id] = card.GetGlobalRect().GetCenter();
                }
            }

            return centers;
        }

        private static bool AreSpellListLayoutCentersEqual(
            Dictionary<string, Vector2> first,
            Dictionary<string, Vector2> second)
        {
            if (first == null || second == null || first.Count != second.Count)
            {
                return false;
            }

            foreach (var pair in first)
            {
                if (!second.TryGetValue(pair.Key, out var other)
                    || pair.Value.DistanceTo(other) > 0.1f)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>等 GridContainer / CenterContainer 完成重排，避免飞牌落点落在旧位置后又跳一下。</summary>
        private async System.Threading.Tasks.Task WaitForSpellListLayoutAsync()
        {
            Dictionary<string, Vector2> previous = null;
            for (var frame = 0; frame < 6; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var current = CaptureSpellListLayoutCenters();
                if (previous != null && AreSpellListLayoutCentersEqual(previous, current))
                {
                    return;
                }

                previous = current;
            }
        }

        /// <summary>列表里仍保留的卡牌用真实卡面副本平滑移动到新布局位置，真实控件在到达后恢复显示。</summary>
        private async void BeginSpellListReflow(Dictionary<string, Vector2> oldCenters)
        {
            if (oldCenters == null || oldCenters.Count == 0)
            {
                return;
            }

            var entries = new List<(Control Card, Control Ghost)>();
            foreach (var option in SpellOptions)
            {
                var card = GetAvailableCardNode(option.id);
                if (card == null || !IsInstanceValid(card) || !card.Visible
                    || !oldCenters.TryGetValue(option.id, out var oldCenter)
                    || card.Modulate.A <= 0.01f)
                {
                    continue;
                }

                var ghost = CreateSpellGhost(option.id, oldCenter, 1f);
                if (ghost == null)
                {
                    continue;
                }

                ghost.Name = $"SpellListReflowGhost_{option.id}";
                SetSpellControlAlpha(card, 0f);
                entries.Add((card, ghost));
            }

            if (entries.Count == 0)
            {
                return;
            }

            await WaitForSpellListLayoutAsync();
            foreach (var entry in entries)
            {
                if (!IsInstanceValid(entry.Card) || !IsInstanceValid(entry.Ghost))
                {
                    SetSpellControlAlpha(entry.Card, 1f);
                    continue;
                }

                var target = entry.Card.GetGlobalRect().GetCenter();
                AnimateSpellGhostToCenter(entry.Ghost, target, 1f, () => SetSpellControlAlpha(entry.Card, 1f));
            }
        }

        private void BeginSpellDrag(Vector2 point)
        {
            _spellDragActive = true;
            _spellDragGhost = CreateSpellGhost(_spellDragCardId, point);
            _spellDragSourceControl = GetSpellSourceControl(_spellDragKind, _spellDragCardId, _spellDragSlot);
            _spellDragWheelControl = _spellDragSlot >= 0 ? GetSpellWheelSlotNode(_spellDragSlot) : null;
            _spellDragScaleTween?.Kill();
            _spellDragScaleTween = null;
            if (_spellDragGhost != null)
            {
                // 从轮盘槽拿起时先保持槽位大小，再平滑放大到待选列表的卡牌大小。
                var startScale = 1f;
                if (_spellDragKind == SpellDragKind.EquippedSlot && _spellDragSourceControl != null)
                {
                    startScale = GetSpellGhostScaleForControl(_spellDragGhost, _spellDragSourceControl, 0.62f);
                }

                _spellDragGhost.Scale = Vector2.One * startScale;
                if (startScale < 0.999f)
                {
                    _spellDragScaleTween = _spellDragGhost.CreateTween()
                        .SetEase(Tween.EaseType.Out)
                        .SetTrans(Tween.TransitionType.Cubic);
                    _spellDragScaleTween.TweenProperty(_spellDragGhost, "scale", Vector2.One, 0.22f);
                }
            }

            SetSpellControlAlpha(_spellDragSourceControl, 0f);
            if (_spellDragWheelControl != null && _spellDragWheelControl != _spellDragSourceControl)
            {
                SetSpellControlAlpha(_spellDragWheelControl, 0f);
            }

            SetSpellDropPreviewsVisible(true);
            ShowSpellListReturnDropArea(true, _spellDragKind);
            ShowSpellDragFocusMask(true);
            StartSpellSway();
            UpdateSpellDrag(point);
        }

        private void UpdateSpellDrag(Vector2 point)
        {
            if (_spellDragGhost != null && IsInstanceValid(_spellDragGhost))
            {
                // 以卡牌中心为锚点跟随鼠标；不能用 GlobalPosition/Size 计算，
                // 否则缩放过程中 pivot 会被重复计入，导致放大中心偏离指针。
                var localPoint = GetGlobalTransform().AffineInverse() * point;
                _spellDragGhost.Position = localPoint - _spellDragGhost.PivotOffset;
            }

            var target = GetSpellDropSlot(point);
            if (target != _spellDragHoverSlot)
            {
                SetSpellSlotHighlight(_spellDragHoverSlot, false);
                SetSpellDropPreviewHighlight(_spellDragHoverSlot, false);
                _spellDragHoverSlot = target;
                SetSpellSlotHighlight(target, true);
                SetSpellDropPreviewHighlight(target, true);
            }

            var returnArea = GetSpellListReturnDropArea();
            SetSpellListReturnDropHighlight(returnArea != null && returnArea.Visible
                && returnArea.GetGlobalRect().HasPoint(point));
        }

        private void SetSpellSlotHighlight(int index, bool highlighted)
        {
            if (index < 0)
            {
                return;
            }

            var card = GetSpellWheelSlotNode(index);
            var tint = highlighted ? new Color(0.80f, 0.95f, 1f) : Colors.White;
            if (card != null)
            {
                card.Modulate = new Color(tint.R, tint.G, tint.B, card.Modulate.A);
            }
        }

        private void StartSpellSway()
        {
            StopSpellSway();
            _spellSwayActive = true;
            _spellSwayTime = 0f;
            _spellSwaySourceSlot = _spellDragSlot;
            for (var i = 0; i < MaxSpellSlots; i++)
            {
                var card = GetSpellWheelSlotNode(i);
                _spellSwayCards[i] = card != null && card.IsVisibleInTree() && i != _spellSwaySourceSlot;
                if (card != null)
                {
                    card.PivotOffset = card.Size * 0.5f;
                }
            }
        }

        private void StopSpellSway()
        {
            if (!_spellSwayActive)
            {
                return;
            }

            _spellSwayActive = false;
            for (var i = 0; i < MaxSpellSlots; i++)
            {
            }

            _spellSwaySourceSlot = -1;
        }

        private void UpdateSpellSway(float delta)
        {
            if (!_spellSwayActive)
            {
                return;
            }

            _spellSwayTime += delta;
            for (var i = 0; i < MaxSpellSlots; i++)
            {
                if (!_spellSwayCards[i])
                {
                    continue;
                }

                var card = GetSpellWheelSlotNode(i);
                if (card == null)
                {
                    continue;
                }

                var wave = Mathf.Sin(_spellSwayTime * 8.5f + i * 0.8f);
                // 晃动用纯旋转，卡位本身不位移；再叠加轮盘旋转的反向补偿以保持正向。
                var wheel = GetSpellConfigWheelSpinRoot();
                var counter = wheel != null ? -wheel.RotationDegrees : 0f;
                card.RotationDegrees = counter + wave * 6.0f;
            }
        }

        private Control GetSpellDropPreviewNode(int index)
        {
            return GetNodeOrNull<Control>(
                $"SelectLayer/SpellConfigPanel/Panel/Content/SpellWheelRow/WheelPreview/SpellWheelSlots/DropPreview{index + 1}");
        }

        private void SetSpellDropPreviewsVisible(bool visible)
        {
            _spellDropPreviewFadeTween?.Kill();
            _spellDropPreviewFadeTween = null;

            if (visible)
            {
                var showTween = CreateTween().SetParallel(true);
                _spellDropPreviewFadeTween = showTween;
                for (var i = 0; i < MaxSpellSlots; i++)
                {
                    var preview = GetSpellDropPreviewNode(i);
                    if (preview == null)
                    {
                        continue;
                    }

                    // 已有符卡占据的槽位不显示蓝色待放入槽；正在被拖出的源槽
                    // 此时卡面已隐藏，因此仍显示蓝色落点预览。
                    var card = GetSpellWheelSlotNode(i);
                    var shouldShow = card == null || !card.IsVisibleInTree() || card.Modulate.A <= 0.01f;
                    preview.Scale = Vector2.One;
                    preview.SelfModulate = Colors.White;
                    if (!shouldShow)
                    {
                        preview.Visible = false;
                        continue;
                    }

                    preview.Visible = true;
                    preview.Modulate = new Color(0.86f, 0.96f, 1f, 0.95f);
                    preview.SelfModulate = new Color(1f, 1f, 1f, 0f);
                    showTween.TweenProperty(preview, "self_modulate:a", 1f, 0.16f)
                        .SetTrans(Tween.TransitionType.Sine)
                        .SetEase(Tween.EaseType.Out);
                }
                return;
            }

            var hideTween = CreateTween().SetParallel(true);
            var hasVisiblePreview = false;
            for (var i = 0; i < MaxSpellSlots; i++)
            {
                var preview = GetSpellDropPreviewNode(i);
                if (preview == null || !preview.Visible)
                {
                    continue;
                }

                hasVisiblePreview = true;
                hideTween.TweenProperty(preview, "self_modulate:a", 0f, 0.14f)
                    .SetTrans(Tween.TransitionType.Sine)
                    .SetEase(Tween.EaseType.Out);
            }

            if (!hasVisiblePreview)
            {
                hideTween.Kill();
                return;
            }

            _spellDropPreviewFadeTween = hideTween;
            hideTween.Chain().TweenCallback(Callable.From(() =>
            {
                if (_spellDropPreviewFadeTween == hideTween)
                {
                    for (var i = 0; i < MaxSpellSlots; i++)
                    {
                        var preview = GetSpellDropPreviewNode(i);
                        if (preview != null)
                        {
                            preview.Visible = false;
                            preview.SelfModulate = Colors.White;
                        }
                    }
                    _spellDropPreviewFadeTween = null;
                }
            }));
        }

        private void SetSpellDropPreviewHighlight(int index, bool highlighted)
        {
            if (index < 0)
            {
                return;
            }

            var preview = GetSpellDropPreviewNode(index);
            if (preview == null)
            {
                return;
            }

            preview.PivotOffset = preview.Size * 0.5f;
            preview.Scale = highlighted ? Vector2.One * 1.18f : Vector2.One;
            preview.Modulate = highlighted
                ? new Color(0.84f, 0.97f, 1f, 1f)
                : new Color(0.86f, 0.96f, 1f, 0.95f);
        }

        private void ClearSpellDragVisuals(bool keepGhost, bool restoreSource = true)
        {
            _spellDragScaleTween?.Kill();
            _spellDragScaleTween = null;
            ShowSpellDragFocusMask(false);
            ShowSpellListReturnDropArea(false, SpellDragKind.None);
            SetSpellSlotHighlight(_spellDragHoverSlot, false);
            SetSpellDropPreviewHighlight(_spellDragHoverSlot, false);
            SetSpellDropPreviewsVisible(false);
            StopSpellSway();
            _spellDragHoverSlot = -1;
            if (restoreSource)
            {
                SetSpellControlAlpha(_spellDragSourceControl, 1f);
                if (_spellDragWheelControl != null && _spellDragWheelControl != _spellDragSourceControl)
                {
                    SetSpellControlAlpha(_spellDragWheelControl, 1f);
                }
            }

            if (!keepGhost && _spellDragGhost != null && IsInstanceValid(_spellDragGhost))
            {
                _spellDragGhost.QueueFree();
            }

            _spellDragGhost = null;
            _spellDragSourceControl = null;
            _spellDragWheelControl = null;
            _spellDragKind = SpellDragKind.None;
            _spellDragCardId = string.Empty;
            _spellDragSlot = -1;
            _spellDragActive = false;
        }

        private void CancelSpellDrag()
        {
            var ghost = _spellDragGhost;
            var source = _spellDragSourceControl;
            var kind = _spellDragKind;
            var id = _spellDragCardId;
            var slot = _spellDragSlot;
            var returnCenter = _spellDragStartPoint;
            if (kind == SpellDragKind.EquippedSlot)
            {
                returnCenter = GetSpellSlotCenter(slot);
            }
            else if (kind == SpellDragKind.AvailableCard)
            {
                var card = GetAvailableCardNode(id);
                if (card != null && IsInstanceValid(card))
                {
                    returnCenter = card.GetGlobalRect().GetCenter();
                }
            }

            var returnScale = ghost != null && source != null
                ? GetSpellGhostScaleForControl(ghost, source, 0.62f)
                : 0.62f;
            ClearSpellDragVisuals(true, restoreSource: false);
            if (ghost != null && IsInstanceValid(ghost))
            {
                if (kind == SpellDragKind.EquippedSlot && slot >= 0)
                {
                    AnimateSpellGhostToWheelSlot(ghost, slot, returnScale, () => SetSpellControlAlpha(source, 1f));
                }
                else
                {
                    AnimateSpellGhostToCenter(ghost, returnCenter, returnScale, () => SetSpellControlAlpha(source, 1f));
                }
            }
            else
            {
                SetSpellControlAlpha(source, 1f);
            }
        }

        private void FinishSpellGhost(Control ghost)
        {
            if (ghost != null && IsInstanceValid(ghost))
            {
                ghost.QueueFree();
            }
        }

        private Control CreateSpellGhost(string spellId, Vector2 center, float initialScale = 1f)
        {
            // 直接复制待选列表中的卡牌，飞行实体保留名称、费用和卡面，避免只出现一张空白卡。
            var template = GetAvailableCardNode(spellId);
            if (template == null || !IsInstanceValid(template))
            {
                return null;
            }

            var ghost = template.Duplicate() as Control;
            if (ghost == null)
            {
                return null;
            }

            ghost.Name = $"SpellCardGhost_{spellId}";
            ghost.Visible = true;
            ghost.Modulate = Colors.White;
            ghost.ZIndex = 1000;
            ghost.MouseFilter = Control.MouseFilterEnum.Ignore;
            if (ghost is BaseButton button)
            {
                button.FocusMode = Control.FocusModeEnum.None;
            }

            var star = ghost.GetNodeOrNull<Control>("Star");
            if (star != null)
            {
                star.Visible = false;
            }

            AddChild(ghost);
            ghost.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft, Control.LayoutPresetMode.KeepSize);
            ghost.Size = template.Size;
            ghost.PivotOffset = ghost.Size * 0.5f;
            ghost.GlobalPosition = center - ghost.Size * 0.5f;
            ghost.Scale = Vector2.One * initialScale;

            foreach (var child in ghost.FindChildren("*", "Control", true, false))
            {
                if (child is Control control)
                {
                    control.MouseFilter = Control.MouseFilterEnum.Ignore;
                }
            }

            return ghost;
        }

        /// <summary>
        /// 飞向轮盘槽位时，每帧重新获取槽位中心，这样轮盘正在旋转时卡牌也会跟着转向目标。
        /// </summary>
        private void AnimateSpellGhostToWheelSlot(Control ghost, int slotIndex, float targetScale, System.Action onArrived = null)
        {
            if (ghost == null || !IsInstanceValid(ghost))
            {
                onArrived?.Invoke();
                return;
            }

            var startCenter = ghost.GetGlobalTransform() * (ghost.Size * 0.5f);
            var startScale = ghost.Scale;
            var endScale = Vector2.One * targetScale;
            var tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            tween.TweenMethod(Callable.From<float>(t =>
            {
                if (!IsInstanceValid(ghost))
                {
                    return;
                }

                var targetCenter = GetSpellSlotCenter(slotIndex);
                var center = startCenter.Lerp(targetCenter, t);
                var local = GetGlobalTransform().AffineInverse() * center;
                ghost.Position = local - ghost.PivotOffset;
                ghost.Scale = startScale.Lerp(endScale, t);
            }), 0f, 1f, 0.24f);
            tween.TweenCallback(Callable.From(() =>
            {
                if (IsInstanceValid(ghost))
                {
                    ghost.QueueFree();
                }

                onArrived?.Invoke();
            }));
        }

        private void AnimateSpellGhostToCenter(Control ghost, Vector2 targetCenter, float targetScale, System.Action onArrived = null)
        {
            if (ghost == null || !IsInstanceValid(ghost))
            {
                onArrived?.Invoke();
                return;
            }

            var tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            tween.TweenProperty(ghost, "position", targetCenter - ghost.Size * 0.5f, 0.24f);
            tween.Parallel().TweenProperty(ghost, "scale", Vector2.One * targetScale, 0.24f);
            tween.TweenCallback(Callable.From(() =>
            {
                if (IsInstanceValid(ghost))
                {
                    ghost.QueueFree();
                }

                onArrived?.Invoke();
            }));
        }

        private void PulseSpellSlot(int index)
        {
            var card = GetSpellWheelSlotNode(index);
            if (card == null || !card.IsVisibleInTree())
            {
                return;
            }

            card.PivotOffset = card.Size * 0.5f;
            card.Scale = Vector2.One * 0.62f;
            var tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
            tween.TweenProperty(card, "scale", Vector2.One, 0.22f);
        }

        private static void UpdateSpellWheelSlots(Control wheel, string[] slots)
        {
            if (wheel == null)
            {
                return;
            }

            for (var i = 0; i < MaxSpellSlots; i++)
            {
                var icon = wheel.GetNodeOrNull<Control>($"CardSlot{i + 1}");
                if (icon != null)
                {
                    var color = icon.Modulate;
                    icon.Modulate = new Color(color.R, color.G, color.B, 1f);
                    icon.Visible = i < slots.Length && !string.IsNullOrEmpty(slots[i]);
                }
            }
        }

        private void HookSpellCardButtons()
        {
            var list = GetNodeOrNull<GridContainer>("%SpellList");
            if (list == null)
            {
                return;
            }

            foreach (var option in SpellOptions)
            {
                var cardButton = list.GetNodeOrNull<TextureButton>($"Card_{option.id}");
                if (cardButton == null)
                {
                    continue;
                }

                cardButton.TooltipText = option.description;
            }
        }

        private void SetSpellHint(string text)
        {
            var hint = GetNodeOrNull<Label>("%SpellHint");
            if (hint != null)
            {
                hint.Text = text;
            }
        }

        public void OnSwitchCharacter()
        {
            _stage?.SwitchCharacter();
        }

        // ---------------------------------------------------------------- 状态机

        /// <summary>唯一的界面切换入口：过渡中或已是目标界面时直接忽略。</summary>
        private void GoTo(Screen target)
        {
            if (_phase == Phase.Transitioning || _screen == target)
            {
                return;
            }

            if (_screen == Screen.Select && target != Screen.Select)
            {
                ResetYinHoverPose();
            }

            _screen = target;
            _phase = Phase.Transitioning;

            CloseNameBoardIfOpen();
            SetInteractive(false);
            CrossFade(target, 0.45f);
            SlideDrawer(target);

            if (target == Screen.Select)
            {
                _stage?.BeginSelect();
            }
            else
            {
                _stage?.ReturnToShrine(() =>
                {
                    if (_phase == Phase.Idle && _screen == Screen.Menu)
                    {
                        SetMenuInteractive(true);
                    }
                });
            }

            MoveCameraTo(CameraPoseFor(target), target == Screen.Select ? 1.5f : 1.4f);
        }

        /// <summary>面板滑入/滑出（show=true 弹回，false 收起）。</summary>
        private void SlidePanelTo(Control panel, bool show, float duration)
        {
            if (panel == null)
            {
                return;
            }

            // 收起时要完全移出屏幕：位移量 = 面板宽度 + 余量
            var slideOut = new Vector2(panel.Size.X + 80f, 0f);
            var target = show ? PanelHome : PanelHome + slideOut;

            var tween = CreateTween().SetEase(show ? Tween.EaseType.Out : Tween.EaseType.In)
                .SetTrans(show ? Tween.TransitionType.Quint : Tween.TransitionType.Cubic);
            tween.TweenProperty(panel, "position", target, duration);
        }

        /// <summary>角色选择面板像抽屉一样从右侧拉出 / 收回（Back 缓动带 Q 弹）。</summary>
        private void SlideDrawer(Screen target)
        {
            var panel = _selectLayer?.GetNodeOrNull<Control>("Panel");
            if (panel == null)
            {
                return;
            }

            if (target == Screen.Select)
            {
                panel.Position = PanelHome + new Vector2(ClosedOffsetX, 0f);   // 每次从同一位置开始
                var tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quint);
                tween.TweenProperty(panel, "position", PanelHome, 0.5f);
            }
            else
            {
                var tween = CreateTween().SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Cubic);
                tween.TweenProperty(panel, "position", PanelHome + new Vector2(ClosedOffsetX, 0f), 0.35f);
            }
        }

        /// <summary>界面层交叉淡化：旧层淡出、新层淡入，期间两层都保持可见。</summary>
        private void CrossFade(Screen target, float duration)
        {
            var incoming = target == Screen.Select ? _selectLayer : _menuLayer;
            var outgoing = target == Screen.Select ? _menuLayer : _selectLayer;
            if (incoming == null || outgoing == null)
            {
                return;
            }

            _uiTween?.Kill();
            incoming.Visible = true;
            outgoing.Visible = true;
            incoming.Modulate = new Color(1f, 1f, 1f, 0f);
            outgoing.Modulate = Colors.White;

            _uiTween = CreateTween().SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Sine);
            _uiTween.SetParallel(true);
            _uiTween.TweenProperty(incoming, "modulate:a", 1f, duration);
            _uiTween.TweenProperty(outgoing, "modulate:a", 0f, duration);
        }

        /// <summary>相机到位：清空历史动画与残留，落位、切层、解锁交互。</summary>
        private void Arrive()
        {
            if (_phase != Phase.Transitioning)
            {
                return;
            }

            _cameraTween?.Kill();
            _cameraTween = null;
            _driftTween?.Kill();
            _driftTween = null;
            _uiTween?.Kill();
            _uiTween = null;

            ApplyCameraPose(CameraPoseFor(_screen));
            _phase = Phase.Idle;
            ApplyLayers();

            var drawer = _selectLayer?.GetNodeOrNull<Control>("Panel");
            if (drawer != null && _screen == Screen.Menu)
            {
                drawer.Position = PanelHome + new Vector2(ClosedOffsetX, 0f);   // 收起状态归位
            }
            SetInteractive(true);

            if (_screen == Screen.Menu)
            {
                StartDrift();
                // 菜单交互等角色消失后再放行（若角色仍在跑，回调里会二次调用）
                if (_stage == null || !_stage.HasCharacters())
                {
                    SetMenuInteractive(true);
                }
            }
        }

        public override void _Process(double delta)
        {
            SyncSpellWheelContentRotations();
            UpdateSpellSway((float)delta);

            if (_phase != Phase.Transitioning)
            {
                return;
            }

            if (Time.GetTicksMsec() < _deadline)
            {
                return;
            }

            if (_cameraTween != null && _cameraTween.IsRunning())
            {
                return;
            }

            Arrive();
        }

        // ---------------------------------------------------------------- 相机

        private (Vector3 position, Vector3 look) CameraPoseFor(Screen screen)
        {
            if (screen == Screen.Select)
            {
                return (Orbit(FocusPos), Orbit(FocusLook));
            }

            return (OverviewPos, OverviewLook);
        }

        private static Vector3 Orbit(Vector3 point)
        {
            var basis = new Basis(Vector3.Up, Mathf.DegToRad(12f)) * new Basis(Vector3.Right, Mathf.DegToRad(-7f));
            return FocusPivot + basis * (point - FocusPivot);
        }

        private void MoveCameraTo((Vector3 position, Vector3 look) pose, float duration)
        {
            if (_camera == null)
            {
                _deadline = Time.GetTicksMsec();
                return;
            }

            _driftTween?.Kill();
            _driftTween = null;
            _cameraTween?.Kill();

            var start = _camera.GlobalTransform;
            _camera.GlobalPosition = pose.position;
            _camera.LookAtFromPosition(pose.position, pose.look, Vector3.Up);
            var end = _camera.GlobalTransform;
            _camera.GlobalTransform = start;

            var control = (start.Origin + pose.position) * 0.5f + new Vector3(-4.2f, 2.2f, 3.2f);
            var tween = CreateTween().SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Sine);
            _cameraTween = tween;
            _deadline = Time.GetTicksMsec() + (ulong)(duration * 1000.0) + 80;

            tween.TweenMethod(Callable.From<float>(t =>
            {
                if (!IsInstanceValid(_camera))
                {
                    return;
                }

                var u = 1f - t;
                var point = u * u * start.Origin + 2f * u * t * control + t * t * pose.position;
                var basis = start.Basis.Slerp(end.Basis, t).Orthonormalized();
                _camera.GlobalTransform = new Transform3D(basis, point);
            }), 0f, 1f, duration);

            tween.TweenCallback(Callable.From(Arrive));
        }

        private void ApplyCameraPose((Vector3 position, Vector3 look) pose)
        {
            if (_camera == null)
            {
                return;
            }

            _camera.GlobalPosition = pose.position;
            _camera.LookAtFromPosition(pose.position, pose.look, Vector3.Up);
        }

        private void StartDrift()
        {
            if (_camera == null)
            {
                return;
            }

            _driftTween?.Kill();
            var basePos = OverviewPos;
            _driftTween = CreateTween().SetLoops();
            _driftTween.TweenProperty(_camera, "position", basePos + new Vector3(1.8f, 0.35f, 0.8f), 9.0f)
                .SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Sine);
            _driftTween.TweenProperty(_camera, "position", basePos - new Vector3(1.4f, 0.15f, 0.5f), 11.0f)
                .SetEase(Tween.EaseType.InOut).SetTrans(Tween.TransitionType.Sine);
        }

        // ---------------------------------------------------------------- UI 层与交互

        private void ApplyLayers()
        {
            if (_menuLayer != null)
            {
                _menuLayer.Visible = _screen == Screen.Menu;
                _menuLayer.Modulate = Colors.White;
                _menuLayer.MouseFilter = _screen == Screen.Menu ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
            }

            if (_selectLayer != null)
            {
                _selectLayer.Visible = _screen == Screen.Select;
                _selectLayer.Modulate = Colors.White;
                _selectLayer.MouseFilter = _screen == Screen.Select ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
            }

            if (GetNodeOrNull<Control>("SelectLayer/SpellConfigPanel") is { } spellLayer && _screen != Screen.Select)
            {
                ClearSpellDragVisuals(false);
                spellLayer.Visible = false;
                spellLayer.Modulate = Colors.White;
            }
        }

        private void SetInteractive(bool enabled)
        {
            SetButtonsDisabled(_menuLayer, !enabled);
            SetButtonsDisabled(_selectLayer, !enabled);
        }

        private void SetMenuInteractive(bool enabled)
        {
            SetButtonsDisabled(_menuLayer, !enabled);
        }

        /// <summary>退出与设置不受摄像机过渡影响，始终保持可用。</summary>
        private static void SetButtonsDisabled(Control layer, bool disabled)
        {
            if (layer == null)
            {
                return;
            }

            foreach (var node in layer.FindChildren("*", "BaseButton", true, false))
            {
                if (node is BaseButton button)
                {
                    if (button.Name == "QuitButton" || button.Name == "SettingsButton")
                    {
                        button.Disabled = false;
                        continue;
                    }

                    button.Disabled = disabled;
                }
            }
        }
    }
}
