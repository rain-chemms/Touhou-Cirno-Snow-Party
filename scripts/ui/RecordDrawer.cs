using Godot;

namespace CirnoSnowParty.UI
{
    /// <summary>
    /// 音乐室右下角的唱片抽屉：可抽拉的面板 + 3D 唱片 + 播放控制。
    /// UI 节点全部搭建在 recordDrawer.tscn 中，本脚本只负责动画、播放与拖放逻辑。
    /// </summary>
    public partial class RecordDrawer : Control
    {
        private sealed class TrackInfo
        {
            public string Path;
            public string TitleKey;
            public string DescKey;
            public string FallbackTitle;
            public string PaletteName;
            public int Order;
        }

        private sealed class TrackMeta
        {
            public string TitleKey;
            public string DescKey;
            public string PaletteName;
            public int Order;
        }

        private sealed class PaletteInfo
        {
            public string TexturePath;
            public Color LabelColor;
            public Color VinylColor;
        }

        // 已知曲目的本地化与配色；其余文件自动按文件名生成并循环分配配色
        private static readonly System.Collections.Generic.Dictionary<string, TrackMeta> KnownTracks = new()
        {
            ["Spring Lane ~ Colorful Path"] = new TrackMeta { TitleKey = "UI_MUSIC_TRACK1_TITLE", DescKey = "UI_MUSIC_TRACK1_DESC", PaletteName = "red", Order = 0 },
            ["Tomboyish Girl in Love"] = new TrackMeta { TitleKey = "UI_MUSIC_TRACK2_TITLE", DescKey = "UI_MUSIC_TRACK2_DESC", PaletteName = "blue", Order = 1 },
            ["ReverseIdeology"] = new TrackMeta { TitleKey = "UI_MUSIC_TRACK3_TITLE", DescKey = "UI_MUSIC_TRACK3_DESC", PaletteName = "violet", Order = 2 },
            ["Heian Alien"] = new TrackMeta { TitleKey = "UI_MUSIC_TRACK4_TITLE", DescKey = "UI_MUSIC_TRACK4_DESC", PaletteName = "teal", Order = 3 },
        };

        private static readonly string[] UnknownPalettes = { "emerald", "amber", "rose", "silver", "gold", "ivory" };

        private static readonly System.Collections.Generic.Dictionary<string, PaletteInfo> Palettes = BuildPalettes();

        private static System.Collections.Generic.Dictionary<string, PaletteInfo> BuildPalettes()
        {
            const string tex = "res://gameAsset/models/buildingMat/scarletDevilMansion/vinylRecord/textures/vinyl_palette_";
            PaletteInfo Make(string name, int labelR, int labelG, int labelB, int vinylR, int vinylG, int vinylB)
            {
                return new PaletteInfo
                {
                    TexturePath = tex + name + ".png",
                    LabelColor = new Color(labelR / 255f, labelG / 255f, labelB / 255f, 1f).SrgbToLinear(),
                    VinylColor = new Color(vinylR / 255f, vinylG / 255f, vinylB / 255f, 1f).SrgbToLinear(),
                };
            }

            return new System.Collections.Generic.Dictionary<string, PaletteInfo>
            {
                ["red"] = Make("red", 188, 76, 66, 27, 30, 36),
                ["blue"] = Make("blue", 61, 110, 155, 18, 28, 38),
                ["violet"] = Make("violet", 119, 82, 145, 30, 24, 38),
                ["teal"] = Make("teal", 48, 137, 153, 12, 29, 35),
                ["emerald"] = Make("emerald", 47, 128, 92, 14, 30, 24),
                ["amber"] = Make("amber", 201, 139, 55, 34, 23, 13),
                ["rose"] = Make("rose", 214, 105, 135, 32, 20, 27),
                ["silver"] = Make("silver", 218, 224, 232, 30, 32, 37),
                ["gold"] = Make("gold", 211, 174, 101, 31, 26, 19),
                ["ivory"] = Make("ivory", 232, 218, 192, 38, 35, 32),
            };
        }

        private static readonly TrackInfo[] Tracks = DiscoverTracks();

        /// <summary>自动扫描 gameAsset/audios/bgm 下的音频文件生成唱片列表；已知曲目用本地化与专属配色，未知文件自动追加。</summary>
        private static TrackInfo[] DiscoverTracks()
        {
            const string folder = "res://gameAsset/audios/bgm";
            var found = new System.Collections.Generic.List<TrackInfo>();
            var unknownIndex = 0;

            var dir = DirAccess.Open(folder);
            if (dir != null)
            {
                dir.ListDirBegin();
                var file = dir.GetNext();
                while (!string.IsNullOrEmpty(file))
                {
                    if (!dir.CurrentIsDir() && !file.StartsWith("."))
                    {
                        var extension = file.GetExtension().ToLowerInvariant();
                        if (extension == "ogg" || extension == "mp3" || extension == "wav" || extension == "flac")
                        {
                            var baseName = file.GetBaseName();
                            var path = folder + "/" + file;
                            if (!ResourceLoader.Exists(path) && GD.Load<AudioStream>(path) == null)
                            {
                                file = dir.GetNext();
                                continue;
                            }

                            if (KnownTracks.TryGetValue(baseName, out var meta))
                            {
                                found.Add(new TrackInfo
                                {
                                    Path = path,
                                    TitleKey = meta.TitleKey,
                                    DescKey = meta.DescKey,
                                    FallbackTitle = baseName,
                                    PaletteName = meta.PaletteName,
                                    Order = meta.Order,
                                });
                            }
                            else
                            {
                                found.Add(new TrackInfo
                                {
                                    Path = path,
                                    TitleKey = string.Empty,
                                    DescKey = "UI_MUSIC_TRACK_UNKNOWN_DESC",
                                    FallbackTitle = baseName,
                                    PaletteName = UnknownPalettes[unknownIndex % UnknownPalettes.Length],
                                    Order = 100 + unknownIndex,
                                });
                                unknownIndex++;
                            }
                        }
                    }

                    file = dir.GetNext();
                }

                dir.ListDirEnd();
            }

            if (found.Count == 0)
            {
                // 目录读取失败时退回内置曲目（保证旧版本存档/导出仍可用）
                foreach (var key in KnownTracks.Keys)
                {
                    var meta = KnownTracks[key];
                    var fallbackPath = folder + "/" + key + ".ogg";
                    if (!ResourceLoader.Exists(fallbackPath))
                    {
                        continue;
                    }

                    found.Add(new TrackInfo
                    {
                        Path = fallbackPath,
                        TitleKey = meta.TitleKey,
                        DescKey = meta.DescKey,
                        FallbackTitle = key,
                        PaletteName = meta.PaletteName,
                        Order = meta.Order,
                    });
                }
            }

            found.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.Compare(a.FallbackTitle, b.FallbackTitle, System.StringComparison.OrdinalIgnoreCase));
            return found.ToArray();
        }

        private static PaletteInfo GetPalette(int trackIndex)
        {
            if (trackIndex < 0 || trackIndex >= Tracks.Length)
            {
                return Palettes["red"];
            }

            var name = Tracks[trackIndex].PaletteName;
            return Palettes.TryGetValue(name, out var palette) ? palette : Palettes["red"];
        }

        private static string GetTrackTitle(TrackInfo track)
        {
            return string.IsNullOrEmpty(track.TitleKey) ? track.FallbackTitle : TranslationServer.Translate(track.TitleKey);
        }

        private static string GetTrackDesc(TrackInfo track)
        {
            return string.IsNullOrEmpty(track.DescKey) ? string.Empty : TranslationServer.Translate(track.DescKey);
        }

        private const float DrawerScale = 0.72f;
        private const int ClosedVisible = 100;
        private const float TargetVolumeDb = -9f;
        private const float SilentVolumeDb = -60f;

        // 唱片背后的居中标题：静止时透明，拿起唱片时以字体属性过渡显示。
        private const float RecordSlotTitleIdleFontSize = 30f;
        private const float RecordSlotTitleShownFontSize = 36f;
        private const int RecordSlotTitleIdleOutline = 4;
        private const int RecordSlotTitleShownOutline = 8;
        private const float RecordSlotTitleShowTime = 0.28f;
        private const float RecordSlotTitleHideTime = 0.18f;
        private static readonly Color RecordSlotTitleIdleColor = new(0.76f, 0.87f, 0.97f, 1f);
        private static readonly Color RecordSlotTitleShownColor = new(0.97f, 0.985f, 1f, 1f);
        private static readonly Color RecordSlotTitleIdleOutlineColor = new(0.02f, 0.05f, 0.12f, 0.55f);
        private static readonly Color RecordSlotTitleShownOutlineColor = new(0.02f, 0.05f, 0.12f, 0.95f);

        /// <summary>留声机的大致屏幕坐标（由 MusicRoom 注入，用于拖放判定与飞回起点）。</summary>
        public System.Func<Vector2?> GramophoneScreenProvider;

        /// <summary>精确的 3D 模型拾取回调（由 MusicRoom 注入，鼠标是否命中留声机网格）。</summary>
        public System.Func<Vector2, bool> GramophoneHoverTest;

        private AnimationPlayer _gramophone;
        private Node3D _gramophoneNode;
        private MeshInstance3D _recordMesh;
        private readonly System.Collections.Generic.List<MeshInstance3D> _gramophoneMeshes = new();
        private readonly System.Collections.Generic.List<(MeshInstance3D mesh, int surface)> _gramophoneRecordSurfaces = new();
        private readonly System.Collections.Generic.List<(MeshInstance3D mesh, int surface)> _drawerVinylSurfaces = new();
        private ShaderMaterial _highlightMaterial;
        private bool _switching;
        private int _animationToken;

        /// <summary>当前是否真正在播放音乐（供音乐室音符粒子等表现使用）。</summary>
        public bool IsMusicPlaying => _audio != null && _audio.Playing && !_audio.StreamPaused && !_paused && _gramophoneHasRecord && !_switching;

        private bool _gramophoneHasRecord;
        private int _gramophoneTrack = -1;
        private int _heldTrack = -1;
        private bool _listAnimating;
        private bool _waitingToPlace;
        private Tween _recordTween;
        private const float DragTiltX = -62f;
        private const float DragYawY = 14f;
        private bool _gramophoneHovered;
        private bool _holdingRecord;
        private bool _pressingGramophone;
        private bool _longPressFired;
        private ulong _pressStartMs;
        private const float GramophoneRadius = 140f;
        private const ulong LongPressMs = 420;

        private Control _slide;
        private Button _handle;
        private Control _recordSlot;
        private SubViewportContainer _recordView;
        private Node3D _vinylPivot;
        private TextureButton _playButton;
        private Label _title;
        private Label _recordSlotTitle;
        private Label _desc;
        private Label _timeNow;
        private Label _timeTotal;
        private TextureRect _progressTrack;
        private TextureRect _progressFill;
        private TextureRect _progressKnob;
        private Control _progressHit;
        private AudioStreamPlayer _audio;

        private Vector2 _progressOrigin;
        private float _fillWidth;
        private float _fillInsetX;
        private float _fillHeight;
        private Vector2 _recordHomeLocal = new Vector2(134f, 6f);

        private int _index;
        private bool _open;
        private bool _dragging;
        private bool _seeking;
        private Vector2 _dragHomeGlobal;
        private Tween _slideTween;
        private Tween _fadeTween;
        private Tween _recordSlotTitleTween;
        private float _recordSlotTitleBlend;
        private bool _recordSlotTitleShown;
        private bool _paused;
        private double _pausedPosition;

        public override void _Ready()
        {
            _slide = GetNode<Control>("DrawerSlide");
            _handle = GetNode<Button>("DrawerSlide/HandleButton");
            _recordSlot = GetNode<Control>("DrawerSlide/RecordSlot");
            _recordView = GetNode<SubViewportContainer>("DrawerSlide/RecordSlot/VinylView");
            _vinylPivot = GetNode<Node3D>("DrawerSlide/RecordSlot/VinylView/VinylViewport/VinylPivot");
            _playButton = GetNode<TextureButton>("DrawerSlide/Controller/Buttons/PlayButton");
            _title = GetNode<Label>("DrawerSlide/TrackTitle");
            _recordSlotTitle = GetNodeOrNull<Label>("DrawerSlide/RecordSlot/SlotTrackTitle");
            _desc = GetNode<Label>("DrawerSlide/DescScroll/TrackDesc");
            _timeNow = GetNode<Label>("DrawerSlide/Controller/Timer/TimeNow");
            _timeTotal = GetNode<Label>("DrawerSlide/Controller/Timer/TimeTotal");
            _progressTrack = GetNode<TextureRect>("DrawerSlide/Controller/Timer/TimeBar/ProgressTrack");
            _progressFill = GetNode<TextureRect>("DrawerSlide/Controller/Timer/TimeBar/ProgressFill");
            _progressKnob = GetNode<TextureRect>("DrawerSlide/Controller/Timer/TimeBar/ProgressKnob");
            _progressHit = GetNode<Control>("DrawerSlide/Controller/Timer/TimeBar/ProgressHit");
            _audio = GetNode<AudioStreamPlayer>("MusicPlayer");

            _recordHomeLocal = _recordView.Position;
            _progressOrigin = _progressTrack.Position;
            _fillInsetX = _progressFill.Position.X - _progressOrigin.X;
            _fillWidth = _progressTrack.Size.X - _fillInsetX * 2f;
            _fillHeight = _progressFill.Size.Y;

            StyleDescriptionScrollbar();
            CollectDrawerVinylSurfaces();
            ApplyRecordSlotTitleStyle(0f);

            _handle.Pressed += ToggleOpen;
            _playButton.Pressed += TogglePlay;
            _progressHit.GuiInput += OnProgressInput;
            _recordView.GuiInput += OnRecordViewInput;
            _audio.Finished += OnTrackFinished;

            GetViewport().SizeChanged += OnViewportResized;
            CallDeferred(nameof(ApplyLayout));
            SelectTrack(0, false, false);
        }

        public override void _ExitTree()
        {
            if (GetViewport() != null)
            {
                GetViewport().SizeChanged -= OnViewportResized;
            }

            if (_slideTween != null && _slideTween.IsValid())
            {
                _slideTween.Kill();
            }

            if (_fadeTween != null && _fadeTween.IsValid())
            {
                _fadeTween.Kill();
            }

            if (_recordSlotTitleTween != null && _recordSlotTitleTween.IsValid())
            {
                _recordSlotTitleTween.Kill();
            }
        }

        /// <summary>给滚动容器的内部 VScrollBar 应用贴图（节点本身在场景中已创建）。</summary>
        private void StyleDescriptionScrollbar()
        {
            var descScroll = GetNodeOrNull<ScrollContainer>("DrawerSlide/DescScroll");
            if (descScroll == null)
            {
                return;
            }

            var bar = descScroll.GetVScrollBar();
            bar.CustomMinimumSize = new Vector2(16f, 0f);
            var track = new StyleBoxTexture
            {
                Texture = GD.Load<Texture2D>("res://gameAsset/textures/ui/recordDisplayer/verticalTrack/song_desc_scroll_track.png"),
            };
            var thumb = new StyleBoxTexture
            {
                Texture = GD.Load<Texture2D>("res://gameAsset/textures/ui/recordDisplayer/verticalTrack/song_desc_scroll_thumb.png"),
            };
            bar.AddThemeStyleboxOverride("scroll", track);
            bar.AddThemeStyleboxOverride("grabber", thumb);
            bar.AddThemeStyleboxOverride("grabber_highlight", thumb);
            bar.AddThemeStyleboxOverride("grabber_pressed", thumb);
        }

        // ---------------------------------------------------------------- 抽拉

        private void ApplyLayout()
        {
            if (_slide == null || !IsInsideTree())
            {
                return;
            }

            var viewport = GetViewportRect().Size;
            var closedY = viewport.Y - ClosedVisible;
            var openY = viewport.Y - _slide.Size.Y * DrawerScale + 22f;
            // 抽屉位于画面中央偏右的雪地空白处
            var x = viewport.X * 0.5f + 20f;

            _slide.Position = new Vector2(x, _open ? openY : closedY);
        }

        private void OnViewportResized()
        {
            ApplyLayout();
        }

        private void ToggleOpen()
        {
            _open = !_open;
            if (!IsInsideTree())
            {
                return;
            }

            var viewport = GetViewportRect().Size;
            var target = new Vector2(viewport.X * 0.5f + 20f, _open ? viewport.Y - _slide.Size.Y * DrawerScale + 22f : viewport.Y - ClosedVisible);

            if (_slideTween != null && _slideTween.IsValid())
            {
                _slideTween.Kill();
            }

            _slideTween = CreateTween();
            // 打开时不用 Back-Out：过冲会让抽屉底部短暂离开屏幕底边
            _slideTween.TweenProperty(_slide, "position", target, _open ? 0.42f : 0.3f)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(_open ? Tween.EaseType.Out : Tween.EaseType.In);
        }

        // ---------------------------------------------------------------- 播放

        /// <summary>由 MusicRoom 注入场景里的留声机动画播放器。</summary>
        public void SetGramophoneAnimation(AnimationPlayer anim)
        {
            _gramophone = anim;
            if (_gramophone != null && _gramophone.HasAnimation("Playback"))
            {
                var playback = _gramophone.GetAnimation("Playback");
                if (playback != null && playback.LoopMode == Animation.LoopModeEnum.None)
                {
                    playback.LoopMode = Animation.LoopModeEnum.Linear;
                }
            }

            // 进入音乐室时唱片机上没有唱片：停在 RecordRemove 末尾（唱针抬起、唱片缩没）
            _gramophoneHasRecord = false;
            _gramophoneTrack = -1;
            if (_gramophone != null && _gramophone.HasAnimation("RecordRemove"))
            {
                var remove = _gramophone.GetAnimation("RecordRemove");
                _gramophone.Play("RecordRemove");
                _gramophone.Seek(remove.Length, true);
                _gramophone.Pause();
                if (_recordMesh != null)
                {
                    _recordMesh.Visible = false;
                }
            }
        }

        /// <summary>由 MusicRoom 注入场景里的留声机节点，用于悬停高亮与唱片显隐。</summary>
        public void SetGramophoneNode(Node3D gramophone)
        {
            _gramophoneNode = gramophone;
            _gramophoneMeshes.Clear();
            _recordMesh = null;
            _gramophoneRecordSurfaces.Clear();
            CollectGramophoneMeshes(gramophone);
            if (_recordMesh != null && _recordMesh.Mesh != null)
            {
                for (var i = 0; i < _recordMesh.Mesh.GetSurfaceCount(); i++)
                {
                    _gramophoneRecordSurfaces.Add((_recordMesh, i));
                }
            }

            ApplyDrawerPalette(_index);
            ApplyGramophonePalette(_gramophoneTrack);

            var shader = GD.Load<Shader>("res://gameAsset/shaders/modelHighlight.gdshader");
            if (shader != null)
            {
                _highlightMaterial = new ShaderMaterial { Shader = shader };
            }
        }

        private void CollectDrawerVinylSurfaces()
        {
            _drawerVinylSurfaces.Clear();
            if (_vinylPivot == null)
            {
                return;
            }

            CollectVinylMeshes(_vinylPivot);
        }

        private void CollectVinylMeshes(Node node)
        {
            foreach (var child in node.GetChildren())
            {
                if (child is MeshInstance3D mesh && mesh.Mesh != null)
                {
                    for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
                    {
                        _drawerVinylSurfaces.Add((mesh, i));
                    }
                }

                CollectVinylMeshes(child);
            }
        }

        /// <summary>抽屉里展示的唱片配色：琪露诺的主题曲（第 2 首）使用蓝色唱片贴图，其余保持红色。</summary>
        private void ApplyDrawerPalette(int trackIndex)
        {
            var palette = GD.Load<Texture2D>(GetPalette(trackIndex).TexturePath);

            foreach (var (mesh, surface) in _drawerVinylSurfaces)
            {
                if (!IsInstanceValid(mesh) || mesh.Mesh == null)
                {
                    continue;
                }

                var baseMaterial = mesh.Mesh.SurfaceGetMaterial(surface);
                if (baseMaterial is not StandardMaterial3D standard)
                {
                    continue;
                }

                var material = (StandardMaterial3D)standard.Duplicate();
                material.AlbedoTexture = palette;
                mesh.SetSurfaceOverrideMaterial(surface, material);
            }

            UpdateRecordSlotTitle(trackIndex);
        }

        /// <summary>唱片机上那张唱片的配色（可能与抽屉当前浏览的唱片不同）。</summary>
        private void ApplyGramophonePalette(int trackIndex)
        {
            // 唱片机上没有唱片时按默认红色处理
            var palette = trackIndex >= 0 ? GetPalette(trackIndex) : Palettes["red"];
            var labelColor = palette.LabelColor;
            var vinylColor = palette.VinylColor;

            foreach (var (mesh, surface) in _gramophoneRecordSurfaces)
            {
                if (!IsInstanceValid(mesh) || mesh.Mesh == null)
                {
                    continue;
                }

                var baseMaterial = mesh.Mesh.SurfaceGetMaterial(surface);
                if (baseMaterial is not StandardMaterial3D standard)
                {
                    continue;
                }

                var materialName = standard.ResourceName;
                if (materialName.Contains("Label"))
                {
                    var label = (StandardMaterial3D)standard.Duplicate();
                    label.AlbedoColor = labelColor;
                    mesh.SetSurfaceOverrideMaterial(surface, label);
                }
                else if (materialName.Contains("Vinyl"))
                {
                    var vinyl = (StandardMaterial3D)standard.Duplicate();
                    vinyl.AlbedoColor = vinylColor;
                    mesh.SetSurfaceOverrideMaterial(surface, vinyl);
                }
                else
                {
                    mesh.SetSurfaceOverrideMaterial(surface, null);
                }
            }
        }

        private void CollectGramophoneMeshes(Node node)
        {
            foreach (var child in node.GetChildren())
            {
                if (child is MeshInstance3D mesh)
                {
                    _gramophoneMeshes.Add(mesh);
                    if (mesh.Name == "Gramophone_Record")
                    {
                        _recordMesh = mesh;
                    }
                }

                CollectGramophoneMeshes(child);
            }
        }

        private void StartPlaybackLoop()
        {
            if (_gramophone == null || !_gramophone.HasAnimation("Playback"))
            {
                return;
            }

            if (_gramophone.CurrentAnimation == "Playback" && _gramophone.IsPlaying())
            {
                return;
            }

            _gramophone.Play("Playback");
        }

        private void SelectTrack(int index, bool play, bool animate = false)
        {
            // 逻辑与 UI 立即切换，不等待留声机动画
            _index = Mathf.Clamp(index, 0, Tracks.Length - 1);
            var track = Tracks[_index];
            ApplyDrawerPalette(_index);

            if (_audio != null)
            {
                if (_fadeTween != null && _fadeTween.IsValid())
                {
                    _fadeTween.Kill();
                }

                _audio.Stop();
                var stream = GD.Load<AudioStream>(track.Path);
                if (stream is AudioStreamOggVorbis ogg)
                {
                    ogg.Loop = true;
                }

                _audio.Stream = stream;
                _paused = false;
                _pausedPosition = 0.0;
                _audio.VolumeDb = SilentVolumeDb;
            }

            if (_title != null)
            {
                _title.Text = GetTrackTitle(track);
            }

            if (_desc != null)
            {
                _desc.Text = GetTrackDesc(track);
            }

            UpdateProgressVisual(0f);
            UpdatePlayButton();

            if (animate && _gramophone != null && _gramophone.HasAnimation("RecordPlace"))
            {
                PlayTrackSwap(play);
                return;
            }

            if (play && _audio != null)
            {
                _audio.Play();
                FadeTo(TargetVolumeDb, 0.45f, UpdatePlayButton);
                StartPlaybackLoop();
            }
            else if (_audio != null)
            {
                _audio.VolumeDb = TargetVolumeDb;
            }
        }

        /// <summary>换唱片：有唱片时先等 RecordRemove 取下旧唱片，再让新唱片飞入唱片机，最后 RecordPlace 并播放。</summary>
        private async void PlayTrackSwap(bool playAfter)
        {
            if (_gramophone == null)
            {
                return;
            }

            var anim = _gramophone;
            var newTrack = _index;
            var oldTrack = _gramophoneTrack;
            _switching = true;
            var token = ++_animationToken;

            // 立即停止旧音乐，新曲目的音频流先载入但不播放；文字/按钮同步到即将播放的曲目
            LoadAudioStreamForTrack(newTrack);
            UpdateTrackInfo(newTrack);
            UpdatePlayButton();

            // 等待旧唱片取下期间：唱片停在原位、进入倾斜旋转位、禁止拖动
            _waitingToPlace = _gramophoneHasRecord && anim.HasAnimation("RecordRemove");
            if (_waitingToPlace && _recordView != null)
            {
                _recordView.Visible = true;
                _recordView.ZIndex = 60;
                _recordView.Modulate = Colors.White;
                SetVinylDragPose(true);
            }

            if (_gramophoneHasRecord && anim.HasAnimation("RecordRemove"))
            {
                anim.Play("RecordRemove");
                await ToSignal(anim, "animation_finished");
                if (!IsInsideTree() || token != _animationToken)
                {
                    _waitingToPlace = false;
                    return;
                }
            }

            _waitingToPlace = false;

            // 唱片机取下旧唱片后，当前唱片再从当前位置真实飞到唱片机
            await FlyRecordViewToGramophone(newTrack, token);
            if (!IsInsideTree() || token != _animationToken)
            {
                _waitingToPlace = false;
                return;
            }

            _gramophoneHasRecord = true;
            _gramophoneTrack = newTrack;
            ApplyGramophonePalette(newTrack);
            if (_recordMesh != null)
            {
                _recordMesh.Visible = true;
            }

            // 旧唱片回到循环列表：从唱片机旋转着飞回抽屉
            if (oldTrack >= 0 && oldTrack != newTrack)
            {
                StartDrawerRecordFlyback(oldTrack, null);
            }
            else
            {
                ChooseAvailableDisplay(newTrack, oldTrack);
            }

            UpdateTrackInfo(newTrack);

            anim.Play("RecordPlace");
            await ToSignal(anim, "animation_finished");
            if (!IsInsideTree() || token != _animationToken)
            {
                return;
            }

            _switching = false;
            _waitingToPlace = false;
            if (playAfter && _audio != null)
            {
                _audio.VolumeDb = SilentVolumeDb;
                _audio.Play();
                FadeTo(TargetVolumeDb, 0.45f, UpdatePlayButton);
                StartPlaybackLoop();
                UpdatePlayButton();
            }
        }

        /// <summary>把当前唱片从它当前的屏幕位置（抽屉或拖拽落点）旋转着飞到唱片机。</summary>
        private async System.Threading.Tasks.Task FlyRecordViewToGramophone(int trackIndex, int token)
        {
            if (_recordView == null || _vinylPivot == null)
            {
                return;
            }

            _index = trackIndex;
            ApplyDrawerPalette(trackIndex);

            if (_recordTween != null && _recordTween.IsValid())
            {
                _recordTween.Kill();
            }

            Vector2? point = GramophoneScreenProvider != null ? GramophoneScreenProvider() : null;
            if (!point.HasValue)
            {
                ResetRecordViewToHome();
                return;
            }

            _recordView.Visible = true;
            _recordView.ZIndex = 60;
            _recordView.Modulate = Colors.White;
            _recordView.PivotOffset = _recordView.Size * 0.5f;

            // 与拖动时一致的倾斜姿态
            SetVinylDragPose(true);

            var target = point.Value - _recordView.Size * DrawerScale * 0.36f;
            _recordTween = CreateTween();
            _recordTween.SetParallel(true);
            _recordTween.TweenProperty(_recordView, "global_position", target, 0.55f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
            _recordTween.TweenProperty(_recordView, "scale", new Vector2(0.72f, 0.72f), 0.55f);

            var spin = _vinylPivot.RotationDegrees.Z;
            _recordTween.TweenProperty(_vinylPivot, "rotation_degrees:z", spin + 360f, 0.55f);

            await ToSignal(GetTree().CreateTimer(0.6, true), "timeout");
            if (!IsInsideTree() || token != _animationToken)
            {
                return;
            }

            ResetRecordViewToHome();
        }

        private void ResetRecordViewToHome()
        {
            if (_recordView == null)
            {
                return;
            }

            _recordView.Visible = false;
            _recordView.ZIndex = 5;
            _recordView.Scale = Vector2.One;
            _recordView.PivotOffset = Vector2.Zero;
            _recordView.Position = _recordHomeLocal;
            _recordView.Modulate = Colors.White;
            SetVinylDragPose(false);
        }

        private void TogglePlay()
        {
            if (_audio == null || _audio.Stream == null || _switching)
            {
                return;
            }

            // 只有唱片机上有唱片时才能播放（唱片机上的唱片即当前唱片）
            if (!_gramophoneHasRecord)
            {
                return;
            }

            if (_audio.Playing && !_audio.StreamPaused && !_paused)
            {
                // 淡出到静音后暂停，并让指针抬离唱片
                FadeTo(SilentVolumeDb, 0.35f, () =>
                {
                    if (_audio == null)
                    {
                        return;
                    }

                    _pausedPosition = _audio.GetPlaybackPosition();
                    _paused = true;
                    _audio.StreamPaused = true;
                    _audio.VolumeDb = SilentVolumeDb;

                    if (_gramophone != null)
                    {
                        _gramophone.Pause();
                    }

                    PlayTonearmLift();
                    UpdatePlayButton();
                });
                return;
            }

            // 恢复播放：先把指针放回唱片，再继续播放（从暂停位置）
            if (_gramophone != null && _gramophone.HasAnimation("RecordPlace"))
            {
                PlayTonearmReturnThenResume();
            }
            else
            {
                ResumeAudio();
            }
        }

        /// <summary>暂停时只播放 RecordRemove 的前 1 秒（指针抬起），随后停在抬起的姿态。</summary>
        private async void PlayTonearmLift()
        {
            if (_gramophone == null || !_gramophone.HasAnimation("RecordRemove"))
            {
                return;
            }

            var anim = _gramophone;
            var token = ++_animationToken;
            anim.Play("RecordRemove");

            await ToSignal(GetTree().CreateTimer(1.0, true), "timeout");
            if (!IsInsideTree() || token != _animationToken)
            {
                return;
            }

            anim.Pause();
        }

        /// <summary>恢复时播放 RecordPlace 的最后 1 秒（指针落回唱片），完成后再淡入音乐。</summary>
        private async void PlayTonearmReturnThenResume()
        {
            _switching = true;
            var anim = _gramophone;
            var token = ++_animationToken;

            anim.Play("RecordPlace");
            // 从唱片已完全落稳的位置开始（3.35s），只保留唱针落回的动作，避免唱片再次抬起
            anim.Seek(3.35, true);

            await ToSignal(GetTree().CreateTimer(0.7, true), "timeout");
            if (!IsInsideTree() || token != _animationToken)
            {
                return;
            }

            anim.Pause();
            _switching = false;
            ResumeAudio();
        }

        private void ResumeAudio()
        {
            if (_audio == null)
            {
                return;
            }

            _audio.VolumeDb = SilentVolumeDb;
            if (!_audio.Playing)
            {
                _audio.Play();
                if (_pausedPosition > 0.05)
                {
                    _audio.Seek((float)_pausedPosition);
                }
            }
            else
            {
                _audio.StreamPaused = false;
            }

            _paused = false;
            FadeTo(TargetVolumeDb, 0.45f, UpdatePlayButton);
            StartPlaybackLoop();
            UpdatePlayButton();
        }

        private void FadeTo(float targetDb, float duration, System.Action onDone)
        {
            if (_audio == null)
            {
                return;
            }

            if (_fadeTween != null && _fadeTween.IsValid())
            {
                _fadeTween.Kill();
            }

            _fadeTween = CreateTween();
            _fadeTween.TweenProperty(_audio, "volume_db", targetDb, duration)
                .SetTrans(Tween.TransitionType.Sine)
                .SetEase(Tween.EaseType.InOut);
            if (onDone != null)
            {
                _fadeTween.TweenCallback(Callable.From(onDone));
            }
        }

        private void UpdatePlayButton()
        {
            if (_playButton == null)
            {
                return;
            }

            var playing = _audio != null && _audio.Playing && !_audio.StreamPaused && !_paused;
            var state = playing ? "pause" : "play";
            _playButton.TextureNormal = GD.Load<Texture2D>($"res://gameAsset/textures/ui/recordDisplayer/button/song_{state}_normal.png");
            _playButton.TextureHover = GD.Load<Texture2D>($"res://gameAsset/textures/ui/recordDisplayer/button/song_{state}_hover.png");
            _playButton.TexturePressed = GD.Load<Texture2D>($"res://gameAsset/textures/ui/recordDisplayer/button/song_{state}_pressed.png");
        }

        private void OnTrackFinished()
        {
            if (_audio != null && _audio.Stream != null)
            {
                _audio.Play();
            }
        }

        private void OnProgressInput(InputEvent @event)
        {
            if (_switching)
            {
                return;
            }

            if (@event is InputEventMouseButton button && button.ButtonIndex == MouseButton.Left)
            {
                if (button.Pressed)
                {
                    _seeking = true;
                }
                else
                {
                    _seeking = false;
                }

                SeekFromLocalX(button.Position.X);
                AcceptEvent();
                return;
            }

            if (@event is InputEventMouseMotion && _seeking)
            {
                SeekFromLocalX(((InputEventMouseMotion)@event).Position.X);
                AcceptEvent();
            }
        }

        private void SeekFromLocalX(float localX)
        {
            if (_audio == null || _audio.Stream == null || _progressHit == null)
            {
                return;
            }

            var fraction = Mathf.Clamp(localX / _progressHit.Size.X, 0f, 1f);
            _audio.Seek((float)(fraction * _audio.Stream.GetLength()));
            UpdateProgressVisual(fraction);
        }

        private void UpdateProgressVisual(float fraction)
        {
            var clamped = Mathf.Clamp(fraction, 0f, 1f);
            if (_progressFill != null)
            {
                _progressFill.Size = new Vector2(_fillWidth * clamped, _fillHeight);
            }

            if (_progressKnob != null)
            {
                _progressKnob.Position = new Vector2(_progressOrigin.X + _fillInsetX + _fillWidth * clamped - _progressKnob.Size.X * 0.5f, _progressKnob.Position.Y);
            }
        }

        public override void _Process(double delta)
        {
            UpdateRecordSlotTitleActivation();
            UpdateGramophoneHoverAndHold();

            // 双击/拖拽后等待放入唱片机期间：保持倾斜并慢速自转，提示“已等待放入”，且不可拖动
            if (_waitingToPlace && _vinylPivot != null)
            {
                _vinylPivot.RotateZ((float)(-delta * 0.9f));
                SetVinylDragPose(true);
            }

            if (_audio == null || _audio.Stream == null)
            {
                return;
            }

            var length = _audio.Stream.GetLength();
            var position = _audio.GetPlaybackPosition();

            if (!_seeking)
            {
                UpdateProgressVisual(length > 0.01 ? (float)(position / length) : 0f);
            }

            if (_timeNow != null)
            {
                _timeNow.Text = FormatTime(position);
            }

            if (_timeTotal != null)
            {
                _timeTotal.Text = FormatTime(length);
            }

        }

        private static string FormatTime(double seconds)
        {
            var total = Mathf.Max(0, (int)seconds);
            return $"{total / 60:00}:{total % 60:00}";
        }

        // ---------------------------------------------------------------- 唱片机交互

        private bool IsOverGramophone(Vector2 viewportPos)
        {
            // 优先用 3D 网格三角形拾取，鼠标碰到留声机任意部件都算命中
            if (GramophoneHoverTest != null)
            {
                return GramophoneHoverTest(viewportPos);
            }

            if (GramophoneScreenProvider == null)
            {
                return false;
            }

            var point = GramophoneScreenProvider();
            return point.HasValue && viewportPos.DistanceTo(point.Value) <= GramophoneRadius;
        }

        private bool IsOverDrawerSlot(Vector2 viewportPos)
        {
            if (_recordSlot == null)
            {
                return false;
            }

            var rect = new Rect2(_recordSlot.GlobalPosition, _recordSlot.Size * DrawerScale).Grow(24f);
            return rect.HasPoint(viewportPos);
        }

        private void UpdateGramophoneHoverAndHold()
        {
            var mouse = GetViewport().GetMousePosition();
            var hovered = !_holdingRecord && IsOverGramophone(mouse);
            if (hovered != _gramophoneHovered)
            {
                _gramophoneHovered = hovered;
                ApplyGramophoneHighlight();
            }


            if (_pressingGramophone && !_longPressFired && !_holdingRecord && _gramophoneHasRecord
                && Time.GetTicksMsec() - _pressStartMs >= LongPressMs)
            {
                _longPressFired = true;
                TakeRecordOffGramophone();
            }

            if (_holdingRecord && _recordView != null)
            {
                _recordView.GlobalPosition = GetGlobalMousePosition() - _recordView.Size * DrawerScale * 0.5f;
            }
        }

        private void ApplyGramophoneHighlight()
        {
            foreach (var mesh in _gramophoneMeshes)
            {
                if (!IsInstanceValid(mesh))
                {
                    continue;
                }

                mesh.MaterialOverlay = _gramophoneHovered ? _highlightMaterial : null;
            }
        }

        public override void _UnhandledInput(InputEvent @event)
        {
            if (@event is InputEventMouseButton button && button.ButtonIndex == MouseButton.Left)
            {
                if (button.Pressed)
                {
                    if (_holdingRecord || _switching)
                    {
                        return;
                    }

                    if (!_gramophoneHasRecord || !IsOverGramophone(button.Position))
                    {
                        return;
                    }

                    _pressingGramophone = true;
                    _longPressFired = false;
                    _pressStartMs = Time.GetTicksMsec();
                    AcceptEvent();
                    return;
                }

                if (_holdingRecord)
                {
                    _pressingGramophone = false;
                    EndHoldingRecord(button.Position);
                    AcceptEvent();
                    return;
                }

                if (_pressingGramophone)
                {
                    var wasLongPress = _longPressFired;
                    _pressingGramophone = false;
                    if (!wasLongPress && IsOverGramophone(button.Position))
                    {
                        TogglePlay();
                    }

                    AcceptEvent();
                }
            }
        }

        /// <summary>长按唱片机：抬起指针、暂停音乐，唱片从唱片机飞回抽屉并重新进入循环列表。</summary>
        private void TakeRecordOffGramophone()
        {
            if (!_gramophoneHasRecord || _holdingRecord || _switching)
            {
                return;
            }

            _switching = true;

            if (_fadeTween != null && _fadeTween.IsValid())
            {
                _fadeTween.Kill();
            }

            if (_audio != null)
            {
                _pausedPosition = _audio.GetPlaybackPosition();
                _audio.VolumeDb = SilentVolumeDb;
                if (_audio.Playing)
                {
                    _audio.StreamPaused = true;
                }
            }

            _paused = true;
            _heldTrack = _gramophoneTrack;
            _gramophoneHasRecord = false;
            _gramophoneTrack = -1;
            _index = _heldTrack;
            ApplyDrawerPalette(_index);
            ApplyGramophonePalette(-1);
            UpdateTrackInfo(_index);

            if (_recordMesh != null)
            {
                _recordMesh.Visible = false;
            }

            PlayTonearmLift();

            var takenTrack = _heldTrack;
            StartDrawerRecordFlyback(takenTrack, () => FinishRecordTakenToDrawer());
        }

        private void FinishRecordTakenToDrawer()
        {
            _switching = false;
            _holdingRecord = false;

            if (_fadeTween != null && _fadeTween.IsValid())
            {
                _fadeTween.Kill();
            }

            if (_audio != null)
            {
                _audio.Stop();
                _audio.VolumeDb = SilentVolumeDb;
            }

            _paused = false;
            _pausedPosition = 0.0;
            _heldTrack = -1;
            _gramophoneHasRecord = false;
            _gramophoneTrack = -1;

            if (_recordMesh != null)
            {
                _recordMesh.Visible = false;
            }

            ApplyDrawerPalette(_index);
            UpdateTrackInfo(_index);
            UpdateProgressVisual(0f);
            UpdatePlayButton();
        }

        /// <summary>松开长按拿起的唱片：拖回抽屉唱片区则停止播放；否则放回唱片机（保持暂停）。</summary>
        private void EndHoldingRecord(Vector2 releasePos)
        {
            _holdingRecord = false;
            SetVinylDragPose(false);

            if (_recordView != null)
            {
                _recordView.ZIndex = 5;
                _recordView.Position = _recordHomeLocal;
                _recordView.Scale = Vector2.One;
            }

            if (IsOverDrawerSlot(releasePos))
            {
                // 唱片回到抽屉：唱片机变空并停止播放
                if (_fadeTween != null && _fadeTween.IsValid())
                {
                    _fadeTween.Kill();
                }

                if (_audio != null)
                {
                    _audio.Stop();
                    _audio.VolumeDb = SilentVolumeDb;
                }

                _paused = false;
                _pausedPosition = 0.0;
                _gramophoneHasRecord = false;
                _gramophoneTrack = -1;
                _heldTrack = -1;
                ApplyGramophonePalette(-1);
                ApplyDrawerPalette(_index);
                UpdateTrackInfo(_index);

                if (_gramophone != null && _gramophone.HasAnimation("RecordRemove"))
                {
                    var remove = _gramophone.GetAnimation("RecordRemove");
                    _gramophone.Play("RecordRemove");
                    _gramophone.Seek(remove.Length, true);
                    _gramophone.Pause();
                }

                if (_recordMesh != null)
                {
                    _recordMesh.Visible = false;
                }

                UpdateProgressVisual(0f);
                UpdatePlayButton();
                return;
            }

            // 否则放回唱片机，音乐保持暂停
            var returnedTrack = _heldTrack >= 0 ? _heldTrack : _index;
            _gramophoneHasRecord = true;
            _gramophoneTrack = returnedTrack;
            ApplyGramophonePalette(_gramophoneTrack);
            _heldTrack = -1;
            if (_recordMesh != null)
            {
                _recordMesh.Visible = true;
            }

            // 唱片回到唱片机后从循环列表移除，抽屉显示另一张可用唱片
            ChooseAvailableDisplay(_gramophoneTrack, -1);
            UpdateTrackInfo(_gramophoneTrack);

            ReturnRecordToGramophone();
        }

        private async void ReturnRecordToGramophone()
        {
            if (_gramophone == null || !_gramophone.HasAnimation("RecordPlace"))
            {
                return;
            }

            _switching = true;
            var anim = _gramophone;
            var token = ++_animationToken;
            anim.Play("RecordPlace");
            await ToSignal(anim, "animation_finished");
            if (!IsInsideTree() || token != _animationToken)
            {
                return;
            }

            anim.Pause();
            _switching = false;
            UpdatePlayButton();
        }

        // ---------------------------------------------------------------- 唱片列表浏览 / 放入唱片机

        public override void _Input(InputEvent @event)
        {
            if (@event is InputEventMouseButton wheel && wheel.Pressed
                && (wheel.ButtonIndex == MouseButton.WheelUp || wheel.ButtonIndex == MouseButton.WheelDown))
            {
                if (_recordSlot == null || _recordView == null || !_recordView.IsVisibleInTree())
                {
                    return;
                }

                var mouse = GetViewport().GetMousePosition();
                var rect = new Rect2(_recordSlot.GlobalPosition, _recordSlot.Size * DrawerScale);
                if (rect.HasPoint(mouse))
                {
                    ChangeSelection(wheel.ButtonIndex == MouseButton.WheelDown ? 1 : -1);
                    GetViewport().SetInputAsHandled();
                }
            }
        }

        /// <summary>循环列表中可选的唱片：已经在唱片机上的唱片不出现（每张唱片只有一张）。</summary>
        private System.Collections.Generic.List<int> GetAvailableTrackIndices()
        {
            var list = new System.Collections.Generic.List<int>();
            for (var i = 0; i < Tracks.Length; i++)
            {
                if (_gramophoneHasRecord && i == _gramophoneTrack)
                {
                    continue;
                }

                list.Add(i);
            }

            return list;
        }

        /// <summary>载入某张唱片的音频流（停止状态），用于空唱片机时预览/展示时长或在放入前切换。</summary>
        private void LoadAudioStreamForTrack(int trackIndex)
        {
            if (_audio == null || trackIndex < 0 || trackIndex >= Tracks.Length)
            {
                return;
            }

            if (_fadeTween != null && _fadeTween.IsValid())
            {
                _fadeTween.Kill();
            }

            _audio.Stop();
            var stream = GD.Load<AudioStream>(Tracks[trackIndex].Path);
            if (stream is AudioStreamOggVorbis ogg)
            {
                ogg.Loop = true;
            }

            _audio.Stream = stream;
            _audio.VolumeDb = SilentVolumeDb;
            _paused = false;
            _pausedPosition = 0.0;
        }

        // ---------------------------------------------------------------- 唱片背后标题

        /// <summary>当前展示的唱片（抽屉槽位里的那张）的曲名。</summary>
        private void UpdateRecordSlotTitle(int trackIndex)
        {
            if (_recordSlotTitle == null || trackIndex < 0 || trackIndex >= Tracks.Length)
            {
                return;
            }

            var title = GetTrackTitle(Tracks[trackIndex]);
            if (_recordSlotTitle.Text != title)
            {
                _recordSlotTitle.Text = title;
            }
        }

        /// <summary>只有把唱片从抽屉原位拿起/拖动时才显示背后的曲名。</summary>
        private void UpdateRecordSlotTitleActivation()
        {
            if (_recordSlotTitle == null)
            {
                return;
            }

            var shouldShow = _dragging || _holdingRecord;
            if (shouldShow == _recordSlotTitleShown)
            {
                return;
            }

            _recordSlotTitleShown = shouldShow;
            var target = shouldShow ? 1f : 0f;
            if (_recordSlotTitleTween != null && _recordSlotTitleTween.IsValid())
            {
                _recordSlotTitleTween.Kill();
            }

            _recordSlotTitleTween = CreateTween();
            _recordSlotTitleTween
                .TweenMethod(
                    Callable.From<float>(ApplyRecordSlotTitleStyle),
                    _recordSlotTitleBlend,
                    target,
                    shouldShow ? RecordSlotTitleShowTime : RecordSlotTitleHideTime)
                .SetTrans(Tween.TransitionType.Cubic)
                .SetEase(shouldShow ? Tween.EaseType.Out : Tween.EaseType.In);
        }

        /// <summary>
        /// 曲名标题从原位隐藏到拖动显示时，字体大小、描边大小、字体色和描边色一起平滑过渡。
        /// </summary>
        private void ApplyRecordSlotTitleStyle(float blend)
        {
            if (_recordSlotTitle == null)
            {
                return;
            }

            _recordSlotTitleBlend = Mathf.Clamp(blend, 0f, 1f);
            var t = _recordSlotTitleBlend;
            _recordSlotTitle.Modulate = new Color(1f, 1f, 1f, t);
            _recordSlotTitle.AddThemeFontSizeOverride(
                "font_size",
                Mathf.RoundToInt(Mathf.Lerp(RecordSlotTitleIdleFontSize, RecordSlotTitleShownFontSize, t)));
            _recordSlotTitle.AddThemeConstantOverride(
                "outline_size",
                Mathf.RoundToInt(Mathf.Lerp(RecordSlotTitleIdleOutline, RecordSlotTitleShownOutline, t)));
            _recordSlotTitle.AddThemeColorOverride(
                "font_color",
                RecordSlotTitleIdleColor.Lerp(RecordSlotTitleShownColor, t));
            _recordSlotTitle.AddThemeColorOverride(
                "font_outline_color",
                RecordSlotTitleIdleOutlineColor.Lerp(RecordSlotTitleShownOutlineColor, t));
        }

        /// <summary>下方文字区显示正在播放的唱片；唱片机为空时显示抽屉当前浏览的唱片。</summary>
        private void UpdateTrackInfo(int trackIndex)
        {
            if (trackIndex < 0 || trackIndex >= Tracks.Length)
            {
                return;
            }

            if (_title != null)
            {
                _title.Text = GetTrackTitle(Tracks[trackIndex]);
            }

            if (_desc != null)
            {
                _desc.Text = GetTrackDesc(Tracks[trackIndex]);
            }
        }

        /// <summary>放入新唱片后，从剩余可用唱片里选一张显示（优先刚换下来的那张）。</summary>
        private void ChooseAvailableDisplay(int excludeTrack, int preferTrack)
        {
            var chosen = -1;
            if (preferTrack >= 0 && preferTrack != excludeTrack)
            {
                chosen = preferTrack;
            }

            if (chosen < 0)
            {
                for (var i = 0; i < Tracks.Length; i++)
                {
                    if (i != excludeTrack)
                    {
                        chosen = i;
                        break;
                    }
                }
            }

            if (chosen >= 0)
            {
                _index = chosen;
                ApplyDrawerPalette(_index);
                if (_recordView != null)
                {
                    _recordView.Visible = true;
                }
            }
        }

        /// <summary>滚轮在循环列表中切换唱片（跳过已经在唱片机上的那张）：滑出 → 换唱片/配色 → 滑入。</summary>
        private void ChangeSelection(int direction)
        {
            if (_listAnimating || _switching || _holdingRecord || _dragging || _recordView == null)
            {
                return;
            }

            var available = GetAvailableTrackIndices();
            if (available.Count <= 1)
            {
                return;
            }

            var pos = available.IndexOf(_index);
            if (pos < 0)
            {
                pos = 0;
            }

            var next = available[(pos + (direction >= 0 ? 1 : -1) + available.Count) % available.Count];

            _listAnimating = true;

            if (_recordTween != null && _recordTween.IsValid())
            {
                _recordTween.Kill();
            }

            var home = _recordHomeLocal;
            var sign = direction >= 0 ? 1f : -1f;
            var outOffset = new Vector2(sign * 78f, 0f);
            var inOffset = new Vector2(-sign * 78f, 0f);

            _recordTween = CreateTween();
            _recordTween.SetParallel(true);
            _recordTween.TweenProperty(_recordView, "position", home + outOffset, 0.15f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
            _recordTween.TweenProperty(_recordView, "modulate:a", 0f, 0.15f);
            _recordTween.Chain().TweenCallback(Callable.From(() =>
            {
                if (!IsInsideTree())
                {
                    return;
                }

                _index = next;
                ApplyDrawerPalette(_index);

                // 唱片机有唱片时，下方文字/音频仍属于正在播放的唱片；空机时显示当前浏览的唱片
                if (!_gramophoneHasRecord)
                {
                    LoadAudioStreamForTrack(_index);
                    UpdateTrackInfo(_index);
                    UpdateProgressVisual(0f);
                    UpdatePlayButton();
                }

                _recordView.Position = home + inOffset;
                _recordView.Modulate = new Color(1f, 1f, 1f, 0f);

                var tweenIn = CreateTween();
                tweenIn.SetParallel(true);
                tweenIn.TweenProperty(_recordView, "position", home, 0.18f)
                    .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                tweenIn.TweenProperty(_recordView, "modulate:a", 1f, 0.18f);
                tweenIn.Chain().TweenCallback(Callable.From(() =>
                {
                    _listAnimating = false;
                    _recordView.ZIndex = 5;
                }));
            }));
        }

        /// <summary>把一张唱片从唱片机位置飞回抽屉的唱片放置区（缩小→恢复大小）。</summary>
        private void StartDrawerRecordFlyback(int trackIndex, System.Action onDone)
        {
            if (_recordView == null)
            {
                onDone?.Invoke();
                return;
            }

            _index = trackIndex;
            ApplyDrawerPalette(_index);

            if (_recordTween != null && _recordTween.IsValid())
            {
                _recordTween.Kill();
            }

            _recordView.Visible = true;
            _recordView.ZIndex = 60;
            _recordView.Modulate = Colors.White;
            _recordView.PivotOffset = _recordView.Size * 0.5f;
            _recordView.Scale = new Vector2(0.82f, 0.82f);
            if (_vinylPivot != null)
            {
                SetVinylDragPose(true);
            }

            var home = HomePositionGlobal();
            Vector2? point = GramophoneScreenProvider != null ? GramophoneScreenProvider() : null;
            _recordView.GlobalPosition = point.HasValue
                ? point.Value - _recordView.Size * DrawerScale * 0.41f
                : home;

            _recordTween = CreateTween();
            _recordTween.SetParallel(true);
            _recordTween.TweenProperty(_recordView, "global_position", home, 0.45f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            _recordTween.TweenProperty(_recordView, "scale", Vector2.One, 0.45f);
            if (_vinylPivot != null)
            {
                var spin = _vinylPivot.RotationDegrees.Z;
                _recordTween.TweenProperty(_vinylPivot, "rotation_degrees:z", spin + 360f, 0.45f);
            }
            _recordTween.Chain().TweenCallback(Callable.From(() =>
            {
                if (_recordView != null)
                {
                    _recordView.ZIndex = 5;
                    _recordView.Position = _recordHomeLocal;
                    _recordView.Scale = Vector2.One;
                    _recordView.PivotOffset = Vector2.Zero;
                    SetVinylDragPose(false);
                }

                onDone?.Invoke();
            }));
        }

        /// <summary>双击唱片 / 拖到唱片机：把抽屉当前唱片放到唱片机上，换下原有唱片，动画结束后播放。</summary>
        private void PlaceDisplayedRecord()
        {
            if (_switching || _holdingRecord || _dragging || _listAnimating)
            {
                return;
            }

            if (_gramophone != null && _gramophone.HasAnimation("RecordPlace"))
            {
                PlayTrackSwap(true);
                return;
            }
            var oldTrack = _gramophoneTrack;
            var newTrack = _index;
            _gramophoneHasRecord = true;
            _gramophoneTrack = newTrack;
            ApplyGramophonePalette(_gramophoneTrack);
            if (_recordMesh != null)
            {
                _recordMesh.Visible = true;
            }

            LoadAudioStreamForTrack(newTrack);
            ChooseAvailableDisplay(newTrack, oldTrack);
            UpdateTrackInfo(newTrack);

            if (_audio != null)
            {
                _audio.Play();
                FadeTo(TargetVolumeDb, 0.45f, UpdatePlayButton);
                StartPlaybackLoop();
            }

            UpdatePlayButton();
        }

        // ---------------------------------------------------------------- 唱片拖动

        private void OnRecordViewInput(InputEvent @event)
        {
            // 等待放入 / 换片 / 列表切换动画期间：唱片不可拖动
            if (@event is InputEventMouseButton guard && guard.Pressed && (_switching || _listAnimating))
            {
                AcceptEvent();
                return;
            }

            if (@event is InputEventMouseButton button && button.ButtonIndex == MouseButton.Left)
            {
                if (button.Pressed && button.DoubleClick)
                {
                    _dragging = false;
                    _recordView.Scale = Vector2.One;
                    _recordView.ZIndex = 5;
                    _recordView.Position = _recordHomeLocal;
                    _recordView.Modulate = Colors.White;
                    SetVinylDragPose(false);
                    PlaceDisplayedRecord();
                    AcceptEvent();
                    return;
                }

                if (button.Pressed)
                {
                    BeginDrag();
                }
                else if (_dragging)
                {
                    EndDrag();
                }

                AcceptEvent();
                return;
            }

            if (@event is InputEventMouseMotion && _dragging)
            {
                UpdateDrag();
                AcceptEvent();
            }
        }

        /// <summary>拖动时的唱片姿态：稍微倾斜，接近当前镜头下唱片机上唱片的椭圆透视。</summary>
        private void SetVinylDragPose(bool dragging)
        {
            if (_vinylPivot == null)
            {
                return;
            }

            var spin = _vinylPivot.RotationDegrees.Z;
            _vinylPivot.RotationDegrees = dragging
                ? new Vector3(DragTiltX, DragYawY, spin)
                : new Vector3(0f, 0f, spin);
        }

        private void BeginDrag()
        {
            if (_switching || _listAnimating || _waitingToPlace)
            {
                return;
            }

            _dragging = true;
            SetVinylDragPose(true);
            _dragHomeGlobal = _recordView.GlobalPosition;
            _recordView.ZIndex = 50;
            _recordView.Scale = new Vector2(1.08f, 1.08f);
            _recordView.PivotOffset = _recordView.Size * 0.5f;
            UpdateDrag();
        }

        private void UpdateDrag()
        {
            if (_recordView == null)
            {
                return;
            }

            var mouse = GetGlobalMousePosition();
            _recordView.GlobalPosition = mouse - _recordView.Size * DrawerScale * 0.5f;
        }

        private void EndDrag()
        {
            _dragging = false;
            SetVinylDragPose(false);
            _recordView.Scale = Vector2.One;

            // 松开鼠标时鼠标仍在唱片机上，才把当前唱片放入唱片机
            var dropped = IsOverGramophone(GetGlobalMousePosition());
            if (dropped)
            {
                // 保持当前落点位置等待唱片机取下旧唱片，不随鼠标移动；随后由 PlayTrackSwap 播放飞入动画
                _recordView.Scale = Vector2.One;
                _recordView.ZIndex = 60;
                _recordView.Modulate = Colors.White;
                PlaceDisplayedRecord();
                return;
            }

            var home = HomePositionGlobal();
            var tween = CreateTween();
            tween.TweenProperty(_recordView, "global_position", home, 0.4f)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            tween.TweenCallback(Callable.From(() =>
            {
                _recordView.ZIndex = 5;
                _recordView.Position = _recordHomeLocal;
            }));
        }

        private Vector2 HomePositionGlobal()
        {
            return _recordSlot.GetGlobalTransform() * _recordHomeLocal;
        }

    }
}
