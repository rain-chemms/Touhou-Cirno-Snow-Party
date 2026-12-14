using Godot;
using System.Collections.Generic;

namespace CirnoSnowParty.UI
{
    /// <summary>幻想乡航拍地图选择：总览 → 地区特写 → 确认进入房间。</summary>
    public partial class MapSelectController : Node3D
    {
        private sealed class Location
        {
            public string Id;
            public string Name;
            public string Subtitle;
            public string Desc;
            public string Effect;
            public string Room;
            public Vector3 Position;
            public Color MarkerColor;
        }

        private readonly List<Location> _locations = new();
        private readonly Dictionary<string, Node3D> _markers = new();
        private readonly Dictionary<string, MeshInstance3D> _markerRings = new();
        private readonly Dictionary<string, MeshInstance3D> _markerGlows = new();
        private readonly Dictionary<string, MeshInstance3D> _markerBeams = new();
        private readonly Dictionary<string, Node3D> _markerVisuals = new();
        private readonly Dictionary<string, float> _glowScale = new();
        private readonly Dictionary<string, float> _markerFade = new();
        private readonly Dictionary<string, StandardMaterial3D> _glowMats = new();
        private readonly Dictionary<string, StandardMaterial3D> _beamMats = new();
        private readonly Dictionary<string, ShaderMaterial> _ringMats = new();
        private readonly Dictionary<string, Color> _markerColors = new();
        private readonly Dictionary<string, Label3D> _markerLabels = new();
        private readonly Dictionary<string, (Vector3 Scale, Color Modulate, Color Outline)> _labelBase = new();

        private MeshInstance3D _dome;
        private MeshInstance3D _domeOutline;
        private float _time;

        private Camera3D _camera;
        private Node3D _cameraRig;
        private ColorRect _clouds;
        private ShaderMaterial _cloudMaterial;
        private CanvasLayer _ui;
        private Control _panel;
        private Label _titleLabel;
        private Label _subtitleLabel;
        private Label _descLabel;
        private Label _effectLabel;
        private Button _backButton;
        private Button _confirmButton;

        private Vector3 _overviewPosition = new(0f, 250f, 395f);
        private Vector3 _overviewLookAt = new(0f, 0f, 10f);
        private Location _selected;
        private bool _busy;
        private Tween _cameraTween;
        private Tween _introTween;
        private Button _menuBackButton;
        private Vector3 _lookTarget;
        private float _panelShownX;
        private bool _markersRevealed;
        private float _panelHiddenX;

        public override void _Ready()
        {
            _camera = GetNode<Camera3D>("CameraRig/Camera3D");
            _cameraRig = GetNode<Node3D>("CameraRig");
            _clouds = GetNode<ColorRect>("CloudLayer/Cloud");
            _cloudMaterial = (ShaderMaterial)_clouds.Material;
            _ui = GetNode<CanvasLayer>("UI");

            _panel = _ui.GetNode<Control>("Panel");
            _titleLabel = _ui.GetNode<Label>("Panel/Title");
            _subtitleLabel = _ui.GetNode<Label>("Panel/Subtitle");
            _descLabel = _ui.GetNode<Label>("Panel/Desc");
            _effectLabel = _ui.GetNode<Label>("Panel/Effect");
            _backButton = _ui.GetNode<Button>("Panel/Back");
            _confirmButton = _ui.GetNode<Button>("Panel/Confirm");

            _backButton.Pressed += OnBack;
            _confirmButton.Pressed += OnConfirm;

            CreateMenuBackButton();
            SetupPanelStyle();
            LayoutPanel();
            _panel.Visible = false;

            LoadLocations();
            CreateMarkers();
            PlayIntroClouds();
            SetupNetworkTestHooks();
        }

        /// <summary>右下角「返回」：复用主菜单的 uiButton 预制体（含贴图与动效）。</summary>
        private void CreateMenuBackButton()
        {
            var ui = GetNodeOrNull<CanvasLayer>("UI");
            if (ui == null)
            {
                return;
            }

            var buttonScene = GD.Load<PackedScene>("res://scenes/ui/common/uiButton.tscn");
            _menuBackButton = buttonScene.Instantiate<Button>();
            _menuBackButton.Name = "MenuBack";
            _menuBackButton.Text = "返回";
            _menuBackButton.TooltipText = "返回角色选择";
            _menuBackButton.CustomMinimumSize = new Vector2(140f, 56f);
            _menuBackButton.MouseFilter = Control.MouseFilterEnum.Stop;

            _menuBackButton.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
            _menuBackButton.OffsetLeft = -164f;
            _menuBackButton.OffsetTop = -84f;
            _menuBackButton.OffsetRight = -24f;
            _menuBackButton.OffsetBottom = -24f;

            ui.AddChild(_menuBackButton);

            // 布局完成后再校准果冻动效的缩放中心
            _menuBackButton.CallDeferred(Control.MethodName.SetPivotOffset,
                new Vector2(_menuBackButton.Size.X * 0.5f, _menuBackButton.Size.Y * 0.5f));

            _menuBackButton.Pressed += ReturnToMenu;
        }

        private void ReturnToMenu()
        {
            if (_busy)
            {
                return;
            }

            _busy = true;

            if (CirnoSnowParty.Core.GameState.Instance != null)
            {
                CirnoSnowParty.Core.GameState.Instance.ReturnToModeSelect = true;
            }

            // 镜头回到神社上方的无人机航拍位（进入动画的反向）
            var shrine = GetNodeOrNull<Node3D>("Terrain/Regions/HakureiShrine");
            var focus = shrine != null ? shrine.GlobalPosition : Vector3.Zero;

            var away = _cameraRig.GlobalPosition - focus;
            away.Y = 0f;
            away = away.LengthSquared() > 0.001f ? away.Normalized() : Vector3.Back;

            var aerial = focus + away * 32f + Vector3.Up * 30f;

            var flight = CreateTween().SetParallel();
            flight.TweenProperty(_cameraRig, "global_position", aerial, 0.85f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);

            flight.TweenMethod(Callable.From<Vector3>(v =>
            {
                _lookTarget = v;
                _cameraRig.LookAt(v, Vector3.Up);
            }), _lookTarget, focus + Vector3.Up * 4f, 0.85f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);

            // 镜头到位后再用统一雪幕切回角色选择界面
            flight.Chain().TweenCallback(Callable.From(() =>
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
            }));
        }

        /// <summary>面板贴到屏幕右边缘，并计算滑入/滑出位置。</summary>
        private void LayoutPanel()
        {
            var viewport = GetViewport().GetVisibleRect().Size;
            _panel.AnchorLeft = 0f;
            _panel.AnchorRight = 0f;
            _panel.AnchorTop = 0f;
            _panel.AnchorBottom = 0f;
            _panel.Size = new Vector2(620f, viewport.Y);
            _panelShownX = viewport.X - _panel.Size.X;
            _panelHiddenX = viewport.X;
            _panel.Position = new Vector2(_panelHiddenX, 0f);
        }

        /// <summary>复用九宫格 S 型面板贴图，替代纯色底框。</summary>
        private void SetupPanelStyle()
        {
            var tex = GD.Load<Texture2D>("res://gameAsset/textures/ui/hud/panelCurve.png");
            if (tex == null)
            {
                return;
            }

            var style = new StyleBoxTexture { Texture = tex };
            style.TextureMarginLeft = 186f;
            style.TextureMarginTop = 24f;
            style.TextureMarginRight = 20f;
            style.TextureMarginBottom = 24f;
            style.ContentMarginLeft = 120f;
            style.ContentMarginTop = 26f;
            style.ContentMarginRight = 28f;
            style.ContentMarginBottom = 26f;
            _panel.AddThemeStyleboxOverride("panel", style);
        }

        /// <summary>给地形实体表面套用雪面卡通材质（保留描边表面）。</summary>
        private void ApplyTerrainMaterial()
        {
            var terrain = GetNodeOrNull<MeshInstance3D>("Terrain/GensokyoTerrain/GensokyoTerrain");
            var shader = GD.Load<Shader>("res://gameAsset/shaders/terrainToon.gdshader");
            var tex = GD.Load<Texture2D>("res://gameAsset/textures/terrain/snowGround.png");

            if (terrain == null || shader == null)
            {
                return;
            }

            var mat = new ShaderMaterial { Shader = shader };
            mat.SetShaderParameter("snow_tex", tex);
            mat.SetShaderParameter("tex_scale", 0.05f);

            var count = Mathf.Max(terrain.Mesh.GetSurfaceCount() - 1, 0);
            for (var i = 0; i < count; i++)
            {
                terrain.Mesh.SurfaceSetMaterial(i, mat);
            }

        }


        // ---------------------------------------------------------------- 数据与标记

        private void LoadLocations()
        {
            using var file = FileAccess.Open("res://data/config/mapSelect.json", FileAccess.ModeFlags.Read);
            if (file == null)
            {
                return;
            }

            var json = new Json();
            if (json.Parse(file.GetAsText()) != Error.Ok)
            {
                return;
            }

            var root = json.Data.AsGodotDictionary();
            if (!root.TryGetValue("locations", out var listVariant))
            {
                return;
            }

            foreach (var item in listVariant.AsGodotArray())
            {
                var dict = item.AsGodotDictionary();
                var pos = dict["position"].AsGodotArray();

                _locations.Add(new Location
                {
                    Id = dict["id"].AsString(),
                    Name = dict["name"].AsString(),
                    Subtitle = dict["subtitle"].AsString(),
                    Desc = dict["desc"].AsString(),
                    Effect = dict["effect"].AsString(),
                    Room = dict["room"].AsString(),
                    Position = new Vector3((float)pos[0].AsDouble(), (float)pos[1].AsDouble(), (float)pos[2].AsDouble()),
                    MarkerColor = new Color(
                        (float)dict["markerColor"].AsGodotArray()[0].AsDouble(),
                        (float)dict["markerColor"].AsGodotArray()[1].AsDouble(),
                        (float)dict["markerColor"].AsGodotArray()[2].AsDouble()),
                });
            }
        }

        private void CreateMarkers()
        {
            var root = GetNode<Node3D>("Markers");

            foreach (var loc in _locations)
            {
                var marker = new Area3D
                {
                    Name = "Marker_" + loc.Id,
                    Position = loc.Position + Vector3.Up * 26.0f,
                };

                var shape = new CollisionShape3D
                {
                    Shape = new CylinderShape3D { Radius = 9f, Height = 12f },
                };
                marker.AddChild(shape);

                var mat = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    AlbedoColor = new Color(loc.MarkerColor.R, loc.MarkerColor.G, loc.MarkerColor.B, 0.85f),
                    EmissionEnabled = true,
                    Emission = loc.MarkerColor,
                    EmissionEnergyMultiplier = 1.6f,
                };

                // 所有指示器 3D 模型放在同一个 Visual 节点下，统一随距离缩放
                var visual = new Node3D { Name = "Visual" };
                marker.AddChild(visual);

                var ring = new MeshInstance3D
                {
                    Name = "Ring",
                    Mesh = new TorusMesh { InnerRadius = 6.5f, OuterRadius = 10.0f, RingSegments = 96, Rings = 32 },
                    MaterialOverride = mat,
                    RotationDegrees = new Vector3(90f, 0f, 0f),
                };

                // 指示环使用不吃深度的发光 shader，避免旋转时与建筑穿模
                var ringShader = GD.Load<Shader>("res://gameAsset/shaders/mapMarkerRing.gdshader");
                if (ringShader != null)
                {
                    var ringMaterial = new ShaderMaterial { Shader = ringShader };
                    ringMaterial.SetShaderParameter("ring_color", loc.MarkerColor);
                    ringMaterial.SetShaderParameter("ring_inner", 6.5f);
                    ringMaterial.SetShaderParameter("ring_outer", 10.0f);
                    ring.MaterialOverride = ringMaterial;
                    _ringMats[loc.Id] = ringMaterial;
                }
                visual.AddChild(ring);

                var glow = new MeshInstance3D
                {
                    Name = "Glow",
                    Mesh = new SphereMesh { Radius = 2.2f, Height = 4.4f, RadialSegments = 20, Rings = 12 },
                    MaterialOverride = mat.Duplicate() as StandardMaterial3D,
                };
                visual.AddChild(glow);

                var beamMat = mat.Duplicate() as StandardMaterial3D;
                beamMat.AlbedoColor = new Color(loc.MarkerColor.R, loc.MarkerColor.G, loc.MarkerColor.B, 0.30f);
                var beam = new MeshInstance3D
                {
                    Name = "Beam",
                    Position = new Vector3(0f, 7f, 0f),
                    Mesh = new CylinderMesh { TopRadius = 0.55f, BottomRadius = 1.3f, Height = 14f, RadialSegments = 14 },
                    MaterialOverride = beamMat,
                };
                visual.AddChild(beam);

                var label = new Label3D
                {
                    Name = "Label",
                    Text = loc.Name,
                    Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                    NoDepthTest = true,
                    FontSize = 96,
                    PixelSize = 0.085f,
                    OutlineSize = 26,
                    Modulate = Colors.White,
                    OutlineModulate = new Color(0.1f, 0.25f, 0.45f, 0.9f),
                    Position = new Vector3(0f, 13.0f, 0f),
                };
                marker.AddChild(label);

                marker.SetMeta("mapId", loc.Id);
                marker.AddToGroup("mapMarker");

                root.AddChild(marker);
                _markers[loc.Id] = marker;
                _markerRings[loc.Id] = ring;
                _markerVisuals[loc.Id] = visual;
                _glowScale[loc.Id] = 1f;
                _markerFade[loc.Id] = 0f;
                _markerColors[loc.Id] = loc.MarkerColor;
                _markerGlows[loc.Id] = glow;
                _glowMats[loc.Id] = glow.MaterialOverride as StandardMaterial3D;
                _beamMats[loc.Id] = beamMat;
                _markerBeams[loc.Id] = beam;
                _markerLabels[loc.Id] = label;
                _labelBase[loc.Id] = (label.Scale, label.Modulate, label.OutlineModulate);


                // 浮动动画
                var tween = CreateTween().SetLoops();
                tween.TweenProperty(ring, "position:y", 0.45f, 1.4f).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
                tween.TweenProperty(ring, "position:y", -0.2f, 1.4f).SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
            }
        }

        // ---------------------------------------------------------------- 云雾与镜头

        /// <summary>命令行网络测试：--net-test-host 直接开房并进入第一张地图。</summary>
        private void SetupNetworkTestHooks()
        {
            var args = OS.GetCmdlineUserArgs();
            var enabled = false;
            var port = CirnoSnowParty.Core.NetworkManager.DefaultPort;

            foreach (var arg in args)
            {
                if (arg == "--net-test-host")
                {
                    enabled = true;
                }
                else if (arg.StartsWith("--net-test-host=")
                    && int.TryParse(arg.Substring("--net-test-host=".Length), out var parsedPort))
                {
                    enabled = true;
                    port = parsedPort;
                }
            }

            if (!enabled)
            {
                return;
            }

            GetTree().CreateTimer(0.5).Timeout += () =>
            {
                if (_locations.Count == 0)
                {
                    GD.Print("[NetTest] host: no locations");
                    return;
                }

                var network = CirnoSnowParty.Core.NetworkManager.Instance;
                if (network == null)
                {
                    GD.Print("[NetTest] host: NetworkManager missing");
                    return;
                }

                var location = _locations[0];
                var hosted = network.Host(port);
                network.SetRoomInfo(location.Id, location.Room, location.Name, CirnoSnowParty.Core.GameState.ModeTitle(CirnoSnowParty.Core.GameState.Instance?.Mode));
                GD.Print($"[NetTest] host {location.Id} result={hosted} ip={network.RoomIp}:{network.RoomPort}");

                if (CirnoSnowParty.Core.GameState.Instance != null)
                {
                    CirnoSnowParty.Core.GameState.Instance.MapId = location.Id;
                    CirnoSnowParty.Core.GameState.Instance.ShowRoomPlayerPanels = true;
                }

                GetTree().CreateTimer(0.8).Timeout += () =>
                {
                    var transition = CirnoSnowParty.Core.SceneTransition.Instance;
                    if (transition != null)
                    {
                        transition.Play(location.Room, cameraMove: false);
                    }
                    else
                    {
                        GetTree().ChangeSceneToFile(location.Room);
                    }
                };
            };
        }

        private void PlayIntroClouds()
        {
            // 转场统一为雪幕；这里只保留一段轻微的入场下落镜头，
            // 与上一场景的抬升衔接
            _markersRevealed = true;
            _cloudMaterial.SetShaderParameter("density", 0.0f);
            FadeLabels(false);

            _cameraRig.Position = _overviewPosition + new Vector3(0f, 24f, -14f);
            _cameraRig.RotationDegrees = new Vector3(-40f, 0f, 0f);

            _lookTarget = _cameraRig.ToGlobal(new Vector3(0f, 0f, -120f));
            _cameraRig.LookAt(_lookTarget, Vector3.Up);

            _introTween = CreateTween().SetParallel();
            _introTween.TweenProperty(_cameraRig, "position", _overviewPosition, 1.1f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
            _introTween.TweenProperty(_cameraRig, "rotation_degrees", new Vector3(-36f, 0f, 0f), 1.1f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);

            var introLook = CreateTween();
            introLook.TweenMethod(Callable.From<Vector3>(v =>
            {
                _lookTarget = v;
                _cameraRig.LookAt(v, Vector3.Up);
            }), _lookTarget, _overviewLookAt, 1.1f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
        }

        private void FocusCamera(Location loc)
        {
            _introTween?.Kill();
            _cameraTween?.Kill();
            _cloudMaterial.SetShaderParameter("density", 0.0f);
            _markersRevealed = true;

            // 相机保持在后上方，注视点偏向目标的右上方 => 目标落在画面左下
            var target = loc.Position + new Vector3(46f, 64f, 46f);
            var toTarget = (loc.Position - target);
            toTarget.Y = 0f;
            var forward = toTarget.LengthSquared() > 0.001f ? toTarget.Normalized() : Vector3.Forward;
            var right = forward.Cross(Vector3.Up).Normalized();

            var lookAt = loc.Position + Vector3.Up * 12f + right * 26f;

            _cameraTween = CreateTween().SetParallel();
            _cameraTween.TweenProperty(_cameraRig, "position", target, 0.9f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);

            var look = CreateTween();
            look.TweenMethod(Callable.From<Vector3>(v =>
            {
                _lookTarget = v;
                _cameraRig.LookAt(v, Vector3.Up);
            }), _lookTarget, lookAt, 0.9f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
        }

        private void BackToOverview()
        {
            _introTween?.Kill();
            _cameraTween?.Kill();

            _cameraTween = CreateTween().SetParallel();
            _cameraTween.TweenProperty(_cameraRig, "position", _overviewPosition, 0.9f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);

            var look = CreateTween();
            look.TweenMethod(Callable.From<Vector3>(v =>
            {
                _lookTarget = v;
                _cameraRig.LookAt(v, Vector3.Up);
            }), _lookTarget, _overviewLookAt, 0.9f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
        }

        public override void _Process(double delta)
        {
            var dt = (float)delta;
            _time += dt;

            // 结界极缓慢转动，网格有细微流动感
            if (_dome != null) _dome.RotateY(dt * 0.015f);
            if (_domeOutline != null) _domeOutline.RotateY(dt * 0.012f);

            // 未选中的标记保持呼吸；选中的标记更大更亮
            foreach (var pair in _markerGlows)
            {
                var selected = _selected != null && _selected.Id == pair.Key;
                var phase = pair.Key.GetHashCode() * 0.01f;
                var pulse = 1f + 0.12f * Mathf.Sin(_time * 2.1f + phase);

                // 整个指示器一起做距离补偿，保证屏幕上尺寸稳定
                var distance = _cameraRig.GlobalPosition.DistanceTo(_markers[pair.Key].GlobalPosition);
                var distanceScale = Mathf.Clamp(distance / 260f, 0.7f, 3.6f);

                // 选中时整体淡出并缩小，返回时恢复
                var fadeTarget = (selected || !_markersRevealed) ? 0f : 1f;
                var fade = _markerFade.TryGetValue(pair.Key, out var cachedFade) ? cachedFade : 1f;
                fade = Mathf.Lerp(fade, fadeTarget, Mathf.Clamp(dt * 5f, 0f, 1f));
                _markerFade[pair.Key] = fade;

                if (_markerVisuals.TryGetValue(pair.Key, out var visual))
                {
                    visual.Scale = Vector3.One * distanceScale * (0.45f + 0.55f * fade);
                }

                if (_ringMats.TryGetValue(pair.Key, out var ringMaterial))
                {
                    ringMaterial.SetShaderParameter("fade", fade);
                }

                var markerColor = _markerColors.TryGetValue(pair.Key, out var color) ? color : Colors.White;

                if (_glowMats.TryGetValue(pair.Key, out var glowMaterial) && glowMaterial != null)
                {
                    glowMaterial.AlbedoColor = new Color(markerColor.R, markerColor.G, markerColor.B, 0.85f * fade);
                }

                if (_beamMats.TryGetValue(pair.Key, out var beamMaterial))
                {
                    beamMaterial.AlbedoColor = new Color(markerColor.R, markerColor.G, markerColor.B, 0.30f * fade);
                }

                var targetScale = (selected ? 1.35f : 1f) * pulse;
                var current = _glowScale.TryGetValue(pair.Key, out var cached) ? cached : 1f;
                current = Mathf.Lerp(current, targetScale, Mathf.Clamp(dt * 6f, 0f, 1f));
                _glowScale[pair.Key] = current;
                pair.Value.Scale = new Vector3(current, current, current);

                if (_markerRings.TryGetValue(pair.Key, out var ring))
                {
                    ring.RotateY(dt * (selected ? 1.6f : 0.4f));
                }
            }
        }

        // ---------------------------------------------------------------- 交互

        public override void _UnhandledInput(InputEvent @event)
        {
            if (_busy || _camera == null)
            {
                return;
            }

            if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
            {
                var mouse = GetViewport().GetMousePosition();
                var from = _camera.ProjectRayOrigin(mouse);
                var dir = _camera.ProjectRayNormal(mouse);
                var query = PhysicsRayQueryParameters3D.Create(from, from + dir * 500f);
                query.CollideWithAreas = true;

                var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
                if (hit.Count == 0)
                {
                    return;
                }

                var collider = hit["collider"].As<GodotObject>();
                if (collider is Area3D area && area.IsInGroup("mapMarker"))
                {
                    Select(area.GetMeta("mapId").AsString());
                }
            }
        }

        /// <summary>选中区域时标签缩小淡出，返回时恢复。</summary>
        private void FadeLabels(bool dim)
        {
            foreach (var pair in _markerLabels)
            {
                var label = pair.Value;
                if (!IsInstanceValid(label) || !_labelBase.TryGetValue(pair.Key, out var baseValues))
                {
                    continue;
                }

                var tween = CreateTween().SetParallel();
                tween.TweenProperty(label, "scale", baseValues.Scale * (dim ? 0.45f : 1f), 0.35f)
                    .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);

                var main = baseValues.Modulate;
                tween.TweenProperty(label, "modulate",
                    new Color(main.R, main.G, main.B, dim ? 0f : main.A), 0.35f);

                // 描边颜色单独控制，否则文字淡出后描边仍可见
                var outline = baseValues.Outline;
                tween.TweenProperty(label, "outline_modulate",
                    new Color(outline.R, outline.G, outline.B, dim ? 0f : outline.A), 0.35f);
            }
        }

        private void Select(string id)
        {
            var loc = _locations.Find(l => l.Id == id);
            if (loc == null || _busy)
            {
                return;
            }

            if (_selected != null && _markerGlows.TryGetValue(_selected.Id, out var previousGlow))
            {
                previousGlow.Scale = Vector3.One;
            }

            FadeLabels(true);

            _selected = loc;
            _busy = true;

            _titleLabel.Text = loc.Name;
            _subtitleLabel.Text = loc.Subtitle;
            _descLabel.Text = loc.Desc;
            _effectLabel.Text = loc.Effect;

            if (_menuBackButton != null) _menuBackButton.Visible = false;
            _panel.Visible = true;
            _panel.Modulate = new Color(1f, 1f, 1f, 0f);

            FocusCamera(loc);

            _panel.Position = new Vector2(_panelHiddenX, 0f);
            _panel.Modulate = new Color(1f, 1f, 1f, 1f);

            var tween = CreateTween().SetParallel();
            tween.TweenProperty(_panel, "position:x", _panelShownX, 0.32f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(_panel, "modulate:a", 1f, 0.22f);
            tween.Chain().TweenCallback(Callable.From(() => _busy = false));
        }

        private void OnBack()
        {
            if (_busy)
            {
                return;
            }

            _busy = true;
            BackToOverview();

            var tween = CreateTween().SetParallel();
            tween.TweenProperty(_panel, "position:x", _panelHiddenX, 0.26f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
            tween.TweenProperty(_panel, "modulate:a", 0.2f, 0.26f);
            tween.Chain().TweenCallback(Callable.From(() =>
            {
                CreateMenuBackButton();
            SetupPanelStyle();
            LayoutPanel();
            _panel.Visible = false;
                _selected = null;
                FadeLabels(false);
                _busy = false;
            }));
        }

        private void OnConfirm()
        {
            if (_selected == null || _busy)
            {
                return;
            }

            _busy = true;
            if (CirnoSnowParty.Core.GameState.Instance != null)
            {
                CirnoSnowParty.Core.GameState.Instance.MapId = _selected.Id;
                CirnoSnowParty.Core.GameState.Instance.ShowRoomPlayerPanels = true;

                // 选择地图并开始 = 创建本地房间（房主即服务器）
                var network = CirnoSnowParty.Core.NetworkManager.Instance;
                if (network != null)
                {
                    network.Host(CirnoSnowParty.Core.NetworkManager.DefaultPort);
                    network.SetRoomInfo(_selected.Id, _selected.Room, _selected.Name, CirnoSnowParty.Core.GameState.ModeTitle(CirnoSnowParty.Core.GameState.Instance?.Mode));
                }
            }

            // 镜头先俯冲到所选区域上方（神社），再播雪幕切场景
            var focus = _selected.Position;

            var away = _cameraRig.GlobalPosition - focus;
            away.Y = 0f;
            away = away.LengthSquared() > 0.001f ? away.Normalized() : Vector3.Back;

            var aerial = focus + away * 32f + Vector3.Up * 30f;

            var flight = CreateTween().SetParallel();
            flight.TweenProperty(_cameraRig, "global_position", aerial, 0.85f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);

            flight.TweenMethod(Callable.From<Vector3>(v =>
            {
                _lookTarget = v;
                _cameraRig.LookAt(v, Vector3.Up);
            }), _lookTarget, focus + Vector3.Up * 4f, 0.85f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);

            flight.Chain().TweenCallback(Callable.From(() =>
            {
                var transition = CirnoSnowParty.Core.SceneTransition.Instance;
                if (transition != null)
                {
                    transition.Play(_selected.Room, cameraMove: false);
                }
                else
                {
                    GetTree().ChangeSceneToFile(_selected.Room);
                }
            }));
        }
    }
}
