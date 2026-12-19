using Godot;
using CirnoSnowParty.Core;
using CirnoSnowParty.Gameplay;
using System.Collections.Generic;

namespace CirnoSnowParty.UI
{
    /// <summary>
    /// 全局符卡播报：监听所有 PlayerController 的符卡释放事件，
    /// 己方立绘从左侧切入，敌方立绘从右侧切入，显示“XX『符卡名』”。
    /// 左右两侧各自可同时显示多个玩家的播报，立绘与标题按槽位错开。
    /// </summary>
    public partial class SpellBroadcastLayer : Control
    {
        private sealed class CutInView
        {
            public Control Root;
            public TextureRect Portrait;
            public Label Title;
            public ShaderMaterial TitleMaterial;
            public Vector2 RestPosition;
            public Vector2 PortraitRestPosition;
            public Vector2 TitleRestPosition;
            public float SlideDirection;
            public bool IsAlly;
            public bool Active;
            public bool AwaitingCastEnd;
            public bool TitleExitStarted;
            public Tween ActiveTween;
            public Tween TitleTween;
            public SpellCastRequest Request;
        }

        private sealed class SpellCastRequest
        {
            public Texture2D Portrait;
            public string Title;
            public PlayerController Caster;
            public string SpellId;
            public int CastSerial;
        }

        private const float EnterDuration = 0.30f;
        private const float ExitDuration = 0.30f;
        private const float TitleDelay = EnterDuration;
        private const float TitleFadeDuration = 0.26f;
        private const float TitleRiseDuration = 0.24f;
        private const float TitleAppearDrop = 300f;
        private const float TitleEdgeExitDistance = 480f;
        private const float HoldDuration = 1.15f;
        private const float TitleWaitAfterRise =
            EnterDuration + HoldDuration - (TitleDelay + TitleFadeDuration + TitleRiseDuration);
        private const float SlideOffset = 190f;
        private const float TitleOpacity = 0.80f;
        private const int MaxVisiblePerSide = 8;
        private const string TitleFontPath = "res://gameAsset/fonts/maShanZheng/MaShanZheng-Regular.ttf";
        private const string TitleMaterialPath = "res://gameAsset/materials/ui/spellCutInTitle.tres";
        private const string TitleShaderPath = "res://gameAsset/shaders/spellCutInTitle.gdshader";
        private const string BackdropMaterialPath = "res://gameAsset/materials/ui/spellCutInBackdrop.tres";
        private const string BackdropEnemyMaterialPath = "res://gameAsset/materials/ui/spellCutInBackdropEnemy.tres";
        private const string BackdropShaderPath = "res://gameAsset/shaders/spellCutInBackdrop.gdshader";
        private const float BackdropRevealDuration = 0.34f;
        private const float BackdropFadeOutDuration = 0.30f;

        private readonly Queue<SpellCastRequest> _allyQueue = new();
        private readonly Queue<SpellCastRequest> _enemyQueue = new();
        private CutInView[] _allyViews = System.Array.Empty<CutInView>();
        private CutInView[] _enemyViews = System.Array.Empty<CutInView>();
        private ColorRect _allyBackdrop;
        private ColorRect _enemyBackdrop;
        private ShaderMaterial _allyBackdropMaterial;
        private ShaderMaterial _enemyBackdropMaterial;
        private Tween _allyBackdropTween;
        private Tween _enemyBackdropTween;
        private int _allyActiveCount;
        private int _enemyActiveCount;
        private AudioStreamPlayer _sfx;
        private PlayerController _localPlayer;

        public override void _Ready()
        {
            AudioBusSetup.EnsureBuses();
            _allyViews = CreateViews("Ally", -1f, true);
            _enemyViews = CreateViews("Enemy", 1f, false);
            foreach (var view in _allyViews)
            {
                StyleTitle(view?.Title);
            }
            foreach (var view in _enemyViews)
            {
                StyleTitle(view?.Title);
            }

            _allyBackdrop = GetNodeOrNull<ColorRect>("AllyBackdrop");
            _enemyBackdrop = GetNodeOrNull<ColorRect>("EnemyBackdrop");
            _allyBackdropMaterial = CreateBackdropMaterial(true);
            _enemyBackdropMaterial = CreateBackdropMaterial(false);
            if (_allyBackdrop != null && _allyBackdropMaterial != null)
            {
                _allyBackdrop.Material = _allyBackdropMaterial;
                _allyBackdrop.Visible = false;
            }
            if (_enemyBackdrop != null && _enemyBackdropMaterial != null)
            {
                _enemyBackdrop.Material = _enemyBackdropMaterial;
                _enemyBackdrop.Visible = false;
            }

            _sfx = GetNodeOrNull<AudioStreamPlayer>("Sfx");
            if (_sfx != null)
            {
                _sfx.Bus = "SFX";
                _sfx.MaxPolyphony = MaxVisiblePerSide * 2;
            }
            _localPlayer = GetTree().GetFirstNodeInGroup("player") as PlayerController;
            PlayerController.SpellCastBroadcast += OnSpellCastBroadcast;
        }

        public override void _ExitTree()
        {
            PlayerController.SpellCastBroadcast -= OnSpellCastBroadcast;
            foreach (var view in _allyViews)
            {
                view?.ActiveTween?.Kill();
                view?.TitleTween?.Kill();
            }
            foreach (var view in _enemyViews)
            {
                view?.ActiveTween?.Kill();
                view?.TitleTween?.Kill();
            }
            _allyBackdropTween?.Kill();
            _enemyBackdropTween?.Kill();
            _allyBackdropTween = null;
            _enemyBackdropTween = null;
            _allyQueue.Clear();
            _enemyQueue.Clear();
        }

        public override void _Process(double delta)
        {
            if (_allyActiveCount == 0 && _enemyActiveCount == 0)
            {
                return;
            }

            PollTitleWait(_allyViews);
            PollTitleWait(_enemyViews);
        }

        private static void StyleTitle(Label title)
        {
            if (title == null)
            {
                return;
            }

            var font = GD.Load<FontFile>(TitleFontPath);
            if (font != null)
            {
                title.AddThemeFontOverride("font", font);
            }

            title.ZIndex = 10;
            title.AddThemeFontSizeOverride("font_size", 52);
            title.AddThemeColorOverride("font_color", new Color(0.97f, 0.995f, 1f, 1f));
            title.AddThemeColorOverride("font_outline_color", new Color(0.055f, 0.17f, 0.32f, 1f));
            title.AddThemeConstantOverride("outline_size", 4);
            title.AddThemeColorOverride("font_shadow_color", new Color(0.01f, 0.05f, 0.13f, 0.44f));
            title.AddThemeConstantOverride("shadow_offset_x", 1);
            title.AddThemeConstantOverride("shadow_offset_y", 2);
            title.AddThemeConstantOverride("shadow_outline_size", 2);
        }

        private CutInView[] CreateViews(string prefix, float slideDirection, bool isAlly)
        {
            var views = new CutInView[MaxVisiblePerSide];
            for (var i = 0; i < MaxVisiblePerSide; i++)
            {
                var nodeName = i == 0 ? prefix : $"{prefix}{i + 1}";
                views[i] = CreateView(nodeName, slideDirection, isAlly);
            }
            return views;
        }

        private CutInView CreateView(string name, float slideDirection, bool isAlly)
        {
            var root = GetNodeOrNull<Control>(name);
            if (root == null)
            {
                return null;
            }

            root.Visible = false;
            var title = root.GetNodeOrNull<Label>("Title");
            var titleMaterial = CreateTitleMaterial(isAlly);
            if (title != null && titleMaterial != null)
            {
                title.Material = titleMaterial;
            }

            var portrait = root.GetNodeOrNull<TextureRect>("Portrait");
            return new CutInView
            {
                Root = root,
                Portrait = portrait,
                PortraitRestPosition = portrait?.Position ?? Vector2.Zero,
                Title = title,
                TitleMaterial = titleMaterial,
                RestPosition = root.Position,
                TitleRestPosition = title?.Position ?? Vector2.Zero,
                SlideDirection = slideDirection,
                IsAlly = isAlly,
            };
        }

        private static ShaderMaterial CreateTitleMaterial(bool isAlly)
        {
            var baseMaterial = GD.Load<ShaderMaterial>(TitleMaterialPath);
            var material = baseMaterial?.Duplicate() as ShaderMaterial;
            if (material == null)
            {
                var shader = GD.Load<Shader>(TitleShaderPath);
                if (shader == null)
                {
                    return null;
                }
                material = new ShaderMaterial { Shader = shader };
            }

            material.SetShaderParameter("span_left", isAlly ? 140f : 980f);
            material.SetShaderParameter("span_right", isAlly ? 940f : 1780f);
            material.SetShaderParameter("flip", isAlly ? 0f : 1f);
            material.SetShaderParameter("softness", 0.30f);
            material.SetShaderParameter("reveal", 1f);
            return material;
        }

        private static ShaderMaterial CreateBackdropMaterial(bool isAlly)
        {
            var materialPath = isAlly ? BackdropMaterialPath : BackdropEnemyMaterialPath;
            var baseMaterial = GD.Load<ShaderMaterial>(materialPath);
            var material = baseMaterial?.Duplicate() as ShaderMaterial;
            if (material == null)
            {
                var shader = GD.Load<Shader>(BackdropShaderPath);
                if (shader == null)
                {
                    return null;
                }
                material = new ShaderMaterial { Shader = shader };
            }

            // 己方蓝色从左向右擦入/擦出，敌方红色从右向左。
            material.SetShaderParameter("wipe_left", isAlly ? 0f : 960f);
            material.SetShaderParameter("wipe_right", isAlly ? 960f : 1920f);
            material.SetShaderParameter("flip", isAlly ? 0f : 1f);
            material.SetShaderParameter("mirror_x", isAlly ? 0f : 1f);
            material.SetShaderParameter("wipe_softness", 0.45f);
            material.SetShaderParameter("reveal", 0f);
            return material;
        }

        private void ShowSideBackdrop(bool isAlly)
        {
            var backdrop = isAlly ? _allyBackdrop : _enemyBackdrop;
            var material = isAlly ? _allyBackdropMaterial : _enemyBackdropMaterial;
            var previousTween = isAlly ? _allyBackdropTween : _enemyBackdropTween;
            if (backdrop == null || material == null)
            {
                return;
            }

            previousTween?.Kill();
            var wasVisible = backdrop.Visible;
            backdrop.Visible = true;
            if (!wasVisible)
            {
                material.SetShaderParameter("reveal", 0f);
            }

            var tween = CreateTween();
            tween.SetIgnoreTimeScale(true);
            tween.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(material, "shader_parameter/reveal", 1f, BackdropRevealDuration);
            if (isAlly)
            {
                _allyBackdropTween = tween;
            }
            else
            {
                _enemyBackdropTween = tween;
            }
        }

        private void HideSideBackdrop(bool isAlly)
        {
            var backdrop = isAlly ? _allyBackdrop : _enemyBackdrop;
            var material = isAlly ? _allyBackdropMaterial : _enemyBackdropMaterial;
            var previousTween = isAlly ? _allyBackdropTween : _enemyBackdropTween;
            if (backdrop == null || material == null)
            {
                return;
            }

            previousTween?.Kill();
            var tween = CreateTween();
            tween.SetIgnoreTimeScale(true);
            tween.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
            tween.TweenProperty(material, "shader_parameter/reveal", 0f, BackdropFadeOutDuration);
            tween.TweenCallback(Callable.From(() =>
            {
                var activeCount = isAlly ? _allyActiveCount : _enemyActiveCount;
                if (activeCount > 0 || backdrop == null || !IsInstanceValid(backdrop))
                {
                    return;
                }

                backdrop.Visible = false;
                material.SetShaderParameter("reveal", 0f);
            }));
            if (isAlly)
            {
                _allyBackdropTween = tween;
            }
            else
            {
                _enemyBackdropTween = tween;
            }
        }

        private void OnSpellCastBroadcast(PlayerController caster, string spellId)
        {
            if (caster == null || !IsInstanceValid(caster) || string.IsNullOrEmpty(spellId))
            {
                return;
            }

            var request = new SpellCastRequest
            {
                Portrait = ResolvePortrait(caster),
                Title = SpellTitle(spellId),
                Caster = caster,
                SpellId = spellId,
                CastSerial = caster.SpellCastSerial,
            };

            if (IsAllyCaster(caster))
            {
                _allyQueue.Enqueue(request);
                ShowAvailable(_allyViews, _allyQueue);
            }
            else
            {
                _enemyQueue.Enqueue(request);
                ShowAvailable(_enemyViews, _enemyQueue);
            }
        }

        private bool IsAllyCaster(PlayerController caster)
        {
            if (_localPlayer == null || !IsInstanceValid(_localPlayer))
            {
                _localPlayer = GetTree().GetFirstNodeInGroup("player") as PlayerController;
            }

            if (_localPlayer != null && caster == _localPlayer)
            {
                return true;
            }

            // 训练室人偶没有配置阵营，但对本地玩家始终是敌人。
            if (caster.IsTrainingDummy)
            {
                return false;
            }

            return GameState.Instance != null && caster.TeamSide == GameState.Instance.TeamSide;
        }

        private static Texture2D ResolvePortrait(PlayerController caster)
        {
            var id = string.IsNullOrWhiteSpace(caster.CharacterSpriteId) ? "cirno" : caster.CharacterSpriteId.Trim();

            // 兼容两种命名：<id>SpellCutin.png（旧约定）与 <id>.png（当前通用立绘命名）。
            var candidates = new[]
            {
                $"res://gameAsset/textures/characterSprite/{id}SpellCutin.png",
                $"res://gameAsset/textures/characterSprite/{id}.png",
                "res://gameAsset/textures/characterSprite/cirnoSpellCutin.png",
                "res://gameAsset/textures/characterSprite/cirno.png",
            };

            foreach (var path in candidates)
            {
                if (ResourceLoader.Exists(path))
                {
                    return GD.Load<Texture2D>(path);
                }
            }

            return null;
        }

        private static string SpellTitle(string spellId) => spellId switch
        {
            "iceShardBurst" => "冰符『冰晶爆发』",
            "perfectFreeze" => "雪符『完美冻结』",
            _ => spellId,
        };

        private static CutInView FindFreeView(CutInView[] views)
        {
            foreach (var view in views)
            {
                if (view?.Root != null && !view.Active)
                {
                    return view;
                }
            }
            return null;
        }

        private void ShowAvailable(CutInView[] views, Queue<SpellCastRequest> queue)
        {
            while (queue.Count > 0)
            {
                var view = FindFreeView(views);
                if (view == null)
                {
                    return;
                }

                Show(queue.Dequeue(), view);
            }
        }

        private void Show(SpellCastRequest request, CutInView view)
        {
            if (view?.Root == null || view.Portrait == null || view.Title == null)
            {
                return;
            }

            view.ActiveTween?.Kill();
            view.TitleTween?.Kill();
            view.ActiveTween = null;
            view.TitleTween = null;
            view.Active = true;
            view.Request = request;
            view.AwaitingCastEnd = false;
            view.TitleExitStarted = false;
            var sideWasInactive = view.IsAlly ? _allyActiveCount == 0 : _enemyActiveCount == 0;
            if (view.IsAlly)
            {
                _allyActiveCount++;
            }
            else
            {
                _enemyActiveCount++;
            }
            if (sideWasInactive)
            {
                ShowSideBackdrop(view.IsAlly);
            }

            if (request.Portrait != null)
            {
                view.Portrait.Texture = request.Portrait;
            }

            view.Title.Text = request.Title;
            view.Root.Position = view.RestPosition + new Vector2(view.SlideDirection * SlideOffset, 0f);
            view.Root.Modulate = new Color(1f, 1f, 1f, 0f);
            view.Root.Visible = true;
            view.Portrait.Visible = true;
            view.Portrait.Position = view.PortraitRestPosition;
            view.Portrait.Scale = new Vector2(0.965f, 0.965f);
            view.Portrait.Modulate = Colors.White;
            if (view.TitleMaterial != null)
            {
                view.TitleMaterial.SetShaderParameter("reveal", 0f);
                view.Title.Modulate = new Color(1f, 1f, 1f, TitleOpacity);
            }
            else
            {
                view.Title.Modulate = new Color(1f, 1f, 1f, 0f);
            }
            view.Title.Position = view.TitleRestPosition + new Vector2(view.SlideDirection * 28f, TitleAppearDrop);

            var portraitExitPosition = view.PortraitRestPosition + new Vector2(view.SlideDirection * SlideOffset * 0.55f, 0f);
            view.ActiveTween = CreateTween();
            view.ActiveTween.SetIgnoreTimeScale(true);
            view.ActiveTween.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            view.ActiveTween.TweenProperty(view.Root, "position", view.RestPosition, EnterDuration);
            view.ActiveTween.Parallel().TweenProperty(view.Root, "modulate:a", 1f, EnterDuration);
            view.ActiveTween.Parallel().TweenProperty(view.Portrait, "scale", Vector2.One, EnterDuration + 0.08f);
            view.ActiveTween.TweenInterval(HoldDuration);
            view.ActiveTween.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
            view.ActiveTween.TweenProperty(view.Portrait, "position", portraitExitPosition, ExitDuration);
            view.ActiveTween.Parallel().TweenProperty(view.Portrait, "modulate:a", 0f, ExitDuration);
            view.ActiveTween.TweenCallback(Callable.From(() =>
            {
                if (view.Active && view.Portrait != null && IsInstanceValid(view.Portrait))
                {
                    view.Portrait.Visible = false;
                }
            }));

            view.TitleTween = CreateTween();
            view.TitleTween.SetIgnoreTimeScale(true);
            view.TitleTween.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            view.TitleTween.TweenInterval(TitleDelay);
            if (view.TitleMaterial != null)
            {
                view.TitleTween.TweenProperty(view.TitleMaterial, "shader_parameter/reveal", 1f, TitleFadeDuration);
            }
            else
            {
                view.TitleTween.TweenProperty(view.Title, "modulate:a", TitleOpacity, TitleFadeDuration);
            }
            view.TitleTween.Parallel().TweenProperty(
                view.Title,
                "position",
                view.TitleRestPosition + new Vector2(0f, TitleAppearDrop),
                TitleFadeDuration);
            view.TitleTween.TweenProperty(view.Title, "position", view.TitleRestPosition, TitleRiseDuration);
            view.TitleTween.TweenInterval(TitleWaitAfterRise);
            view.TitleTween.TweenCallback(Callable.From(() => OnTitleReady(view)));

            if (_sfx != null)
            {
                _sfx.Play();
            }
        }

        private void OnTitleReady(CutInView view)
        {
            if (view == null || !view.Active || view.TitleExitStarted)
            {
                return;
            }

            view.AwaitingCastEnd = true;
        }

        private void PollTitleWait(CutInView[] views)
        {
            foreach (var view in views)
            {
                if (view == null || !view.Active || !view.AwaitingCastEnd)
                {
                    continue;
                }

                if (IsSpellCastStillActive(view.Request))
                {
                    continue;
                }

                view.AwaitingCastEnd = false;
                StartTitleExit(view);
            }
        }

        private static bool IsSpellCastStillActive(SpellCastRequest request)
        {
            if (request?.Caster == null || !IsInstanceValid(request.Caster))
            {
                return false;
            }

            var caster = request.Caster;
            return caster.SpellCastSerial == request.CastSerial
                && caster.CurrentSpellCastId == request.SpellId
                && caster.IsSpellActionActive;
        }

        private void StartTitleExit(CutInView view)
        {
            if (view == null || !view.Active || view.TitleExitStarted)
            {
                return;
            }

            view.TitleExitStarted = true;
            view.AwaitingCastEnd = false;
            view.TitleTween?.Kill();
            var tween = CreateTween();
            tween.SetIgnoreTimeScale(true);
            tween.SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
            if (view.TitleMaterial != null)
            {
                tween.TweenProperty(view.TitleMaterial, "shader_parameter/reveal", 0f, ExitDuration);
            }
            else
            {
                tween.TweenProperty(view.Title, "modulate:a", 0f, ExitDuration);
            }
            tween.Parallel().TweenProperty(
                view.Title,
                "position",
                view.TitleRestPosition + new Vector2(view.SlideDirection * TitleEdgeExitDistance, 0f),
                ExitDuration);
            tween.TweenCallback(Callable.From(() => FinishCurrent(view)));
            view.TitleTween = tween;
        }

        private void FinishCurrent(CutInView view)
        {
            if (view == null)
            {
                return;
            }

            if (view.Root != null)
            {
                view.Root.Visible = false;
                view.Root.Position = view.RestPosition;
                view.Root.Modulate = Colors.White;
            }

            if (view.Portrait != null)
            {
                view.Portrait.Visible = true;
                view.Portrait.Position = view.PortraitRestPosition;
                view.Portrait.Scale = Vector2.One;
                view.Portrait.Modulate = Colors.White;
            }

            if (view.Title != null)
            {
                view.Title.Modulate = new Color(1f, 1f, 1f, TitleOpacity);
                view.Title.Position = view.TitleRestPosition;
            }
            if (view.TitleMaterial != null)
            {
                view.TitleMaterial.SetShaderParameter("reveal", 0f);
            }

            view.Active = false;
            view.Request = null;
            view.AwaitingCastEnd = false;
            view.TitleExitStarted = false;
            view.ActiveTween?.Kill();
            view.ActiveTween = null;
            view.TitleTween?.Kill();
            view.TitleTween = null;

            if (view.IsAlly)
            {
                _allyActiveCount = System.Math.Max(0, _allyActiveCount - 1);
                ShowAvailable(_allyViews, _allyQueue);
                if (_allyActiveCount == 0)
                {
                    HideSideBackdrop(true);
                }
            }
            else
            {
                _enemyActiveCount = System.Math.Max(0, _enemyActiveCount - 1);
                ShowAvailable(_enemyViews, _enemyQueue);
                if (_enemyActiveCount == 0)
                {
                    HideSideBackdrop(false);
                }
            }
        }
    }
}
