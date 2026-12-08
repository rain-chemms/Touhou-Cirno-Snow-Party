using Godot;
using CirnoSnowParty.Gameplay;

namespace CirnoSnowParty.UI
{
    /// <summary>
    /// 主菜单：单一场景承载 3D 神社背景 + 菜单层 / 选择层 / 设置层。
    /// 相机与交互用「目标屏幕 + 过渡阶段」两个状态量统一驱动，避免快速点击时的竞争。
    /// </summary>
    public partial class MainMenu : Control
    {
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
        private static readonly Vector2 PanelHome = new(1120f, 0f);

        public override void _Ready()
        {
            _camera = GetNodeOrNull<Camera3D>("World/SubViewport/Stage/Camera3D");
            _stage = GetNodeOrNull<Showroom>("World/SubViewport/Stage");
            _menuLayer = GetNodeOrNull<Control>("MenuLayer");
            _selectLayer = GetNodeOrNull<Control>("SelectLayer");
            _settingsLayer = GetNodeOrNull<Control>("SettingsLayer");

            ApplyLayers();
            RefreshYin();
            ApplyCameraPose(CameraPoseFor(Screen.Menu));
            StartDrift();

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

            if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--autostart") >= 0)
            {
                GetTree().CreateTimer(0.5).Timeout += OnStartPressed;
            }
        }

        // ---------------------------------------------------------------- 交互入口

        public void OnStartPressed()
        {
            GoTo(Screen.Select);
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
        public void OnGoPressed()
        {
            var modeLayer = GetNodeOrNull<Control>("ModeLayer");
            if (modeLayer == null)
            {
                return;
            }

            modeLayer.Visible = true;
            modeLayer.Modulate = new Color(1f, 1f, 1f, 0f);
            var tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quad);
            tween.TweenProperty(modeLayer, "modulate:a", 1f, 0.2f);
        }

        public void OnModeBack()
        {
            var modeLayer = GetNodeOrNull<Control>("ModeLayer");
            if (modeLayer != null)
            {
                modeLayer.Visible = false;
            }
        }

        /// <summary>进入训练室（战斗原型）。</summary>
        public void OnTrainingPressed()
        {
            if (CirnoSnowParty.Core.GameState.Instance != null)
            {
                CirnoSnowParty.Core.GameState.Instance.Mode = "training";
            }

            CirnoSnowParty.Core.GameState.GoTo("res://scenes/rooms/trainingRoom.tscn");
        }

        private static readonly (string id, string label, string texture)[] RangedWeapons =
        {
            ("snowball", "雪球", "ranged_snowball"),
            ("snowMissile", "冰锥弹", "ranged_snowMissile"),
            ("snowOfuda", "雪符", "ranged_snowOfuda"),
        };

        private static readonly (string id, string label, string texture)[] MeleeWeapons =
        {
            ("snowSword", "雪剑", "melee_snowSword"),
            ("snowKnife", "冰刃", "melee_snowKnife"),
        };

        /// <summary>打开攻击方式选择面板：kind = "ranged" / "melee"。</summary>
        public void OpenWeaponPanel(string kind)
        {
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

            var options = kind == "ranged" ? RangedWeapons : MeleeWeapons;
            var state = CirnoSnowParty.Core.GameState.Instance;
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
                    if (CirnoSnowParty.Core.GameState.Instance != null)
                    {
                        if (kind == "ranged")
                        {
                            CirnoSnowParty.Core.GameState.Instance.RangedWeapon = captured;
                        }
                        else
                        {
                            CirnoSnowParty.Core.GameState.Instance.MeleeWeapon = captured;
                        }
                    }

                    RefreshYin();
                    CloseWeaponPanel();
                };

                list.AddChild(row);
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
                panel.Position = PanelHome + new Vector2(520f, 0f);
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

            var tween = CreateTween().SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Cubic);
            tween.TweenProperty(layer, "modulate:a", 0f, 0.18f);
            tween.TweenCallback(Callable.From(() =>
            {
                layer.Visible = false;
                layer.Modulate = Colors.White;
                SlidePanelTo(GetNodeOrNull<Control>("SelectLayer/Panel"), true, 0.4f);
            }));
        }

        public void OnRangedYin()
        {
            OpenWeaponPanel("ranged");
        }

        public void OnMeleeYin()
        {
            OpenWeaponPanel("melee");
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
                ranged.TextureNormal = GD.Load<Texture2D>($"res://gameAsset/textures/ui/hud/yinyang/ranged_{state.RangedWeapon}.png");
            }

            if (melee != null)
            {
                melee.TextureNormal = GD.Load<Texture2D>($"res://gameAsset/textures/ui/hud/yinyang/melee_{state.MeleeWeapon}.png");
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

            _screen = target;
            _phase = Phase.Transitioning;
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

            var target = show ? PanelHome : PanelHome + new Vector2(520f, 0f);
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
                panel.Position = PanelHome + new Vector2(520f, 0f);   // 每次从同一位置开始
                var tween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quint);
                tween.TweenProperty(panel, "position", PanelHome, 0.5f);
            }
            else
            {
                var tween = CreateTween().SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Cubic);
                tween.TweenProperty(panel, "position", PanelHome + new Vector2(520f, 0f), 0.35f);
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
                drawer.Position = PanelHome + new Vector2(520f, 0f);   // 收起状态归位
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
