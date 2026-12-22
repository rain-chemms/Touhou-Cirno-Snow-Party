using Godot;
using CirnoSnowParty.Gameplay;
using CirnoSnowParty.Core;

namespace CirnoSnowParty.UI
{
    /// <summary>
    /// 战斗 HUD：实时头部摄像机头像、生命/灵力竖向条、P点、道具、
    /// 基础武器、符卡转盘与必杀技卡槽。
    /// </summary>
    public partial class BattleHud : Control
    {
        private PlayerController _player;
        private ProgressBar _healthBar;
        private ProgressBar _manaBar;
        private Label _healthValueLabel;
        private Label _manaValueLabel;
        private Label _powerValueLabel;
        private Label _itemCountLabel;
        private Label _weaponLabel;
        private TextureRect _spellWheel;
        private Control _spellWheelCardsRoot;
        private Tween _spellWheelTween;
        private int _lastSpellSwitchSerial;
        private string _spellWheelCardsSignature = string.Empty;
        private float _spellWheelTargetDegrees;
        private CanvasItem _itemPanel;
        private CanvasItem _weaponPanel;
        private CanvasItem _ultimatePanel;
        private Tween _actionPanelFadeTween;
        private bool _actionPanelsDimmed;
        private Control? _smallUltimateCard;
        private Control? _bigUltimateCard;
        private Label? _smallUltimateTitleLabel;
        private Label? _bigUltimateTitleLabel;
        private Label? _smallUltimateNameLabel;
        private Label? _bigUltimateNameLabel;
        private TextureRect? _smallUltimateIcon;
        private TextureRect? _bigUltimateIcon;
        private Label? _smallUltimateManaLabel;
        private Label? _bigUltimateManaLabel;
        private string _lastSmallUltimateId = string.Empty;
        private string _lastBigUltimateId = string.Empty;

        private const float HealthBarSmoothTime = 0.34f;
        private const float ManaBarSmoothTime = 0.26f;
        private const float SneakDazedPanelAlpha = 0.1f;
        private const float PanelFadeDuration = 0.24f;
        private const float PanelRestoreDuration = 0.2f;

        private Camera3D _portraitCamera;
        private Skeleton3D _portraitSkeleton;
        private int _portraitHeadBone = -1;

        private enum PortraitCameraState
        {
            Normal,
            EnteringSpell,
            HoldingSpell,
            Returning,
        }

        private PortraitCameraState _portraitCameraState = PortraitCameraState.Normal;
        private bool _portraitCameraInitialized;
        private Vector3 _portraitCameraCurrentFocus;
        private Vector3 _portraitCameraCurrentOffset;
        private Quaternion _portraitCameraCurrentRotation = Quaternion.Identity;
        private float _portraitCameraCurrentFov = PortraitDefaultFov;
        private string _portraitSpellId = string.Empty;
        private Vector3 _portraitSpellFocus;
        private Vector3 _portraitSpellOffset;
        private Quaternion _portraitSpellRotation = Quaternion.Identity;
        private float _portraitSpellFov = PortraitDefaultFov;
        private Vector3 _portraitTransitionStartFocus;
        private Vector3 _portraitTransitionStartOffset;
        private Quaternion _portraitTransitionStartRotation = Quaternion.Identity;
        private float _portraitTransitionStartFov = PortraitDefaultFov;
        private float _portraitTransitionElapsed;
        private const float PortraitSpellEnterDuration = 0.22f;
        private const float PortraitSpellReturnDuration = 0.26f;
        private const float PortraitDefaultFov = 30f;

        private float _displayedHealth;
        private float _displayedMana;
        private bool _barsInitialized;

        public override void _Ready()
        {
            _healthBar = GetNodeOrNull<ProgressBar>("%HealthBar");
            _manaBar = GetNodeOrNull<ProgressBar>("%ManaBar");
            _healthValueLabel = GetNodeOrNull<Label>("%HealthValueLabel");
            _manaValueLabel = GetNodeOrNull<Label>("%ManaValueLabel");
            _powerValueLabel = GetNodeOrNull<Label>("%PowerValueLabel");
            _itemCountLabel = GetNodeOrNull<Label>("%ItemCountLabel");
            _weaponLabel = GetNodeOrNull<Label>("%WeaponLabel");
            _spellWheel = GetNodeOrNull<TextureRect>("Ultimate&SpellPanel/SpellWheelPanel/SpellWheel");
            if (_spellWheel != null)
            {
                _spellWheel.PivotOffset = _spellWheel.Size * 0.5f;
                _spellWheelTargetDegrees = SpellWheelAnimation.SnapAngle(_spellWheel.RotationDegrees);
                _spellWheel.Material = GD.Load<Material>("res://gameAsset/materials/ui/spellWheelSkin.tres");
            }

            _spellWheelCardsRoot = GetNodeOrNull<Control>("%SpellWheelCards");
            // 战前配置的符卡在 HUD 就绪时就显示，不依赖玩家节点或施法事件。
            UpdateSpellWheelCards();

            _itemPanel = GetNodeOrNull<CanvasItem>("ItemPanel");
            _weaponPanel = GetNodeOrNull<CanvasItem>("WeaponPanel");
            _ultimatePanel = GetNodeOrNull<CanvasItem>("Ultimate&SpellPanel");

            _smallUltimateCard = GetNodeOrNull<Control>("Ultimate&SpellPanel/SmallUltimateCard");
            _bigUltimateCard = GetNodeOrNull<Control>("Ultimate&SpellPanel/BigUltimateCard");
            _smallUltimateTitleLabel = GetNodeOrNull<Label>("Ultimate&SpellPanel/SmallUltimateCard/CardTitle");
            _bigUltimateTitleLabel = GetNodeOrNull<Label>("Ultimate&SpellPanel/BigUltimateCard/CardTitle");
            _smallUltimateNameLabel = GetNodeOrNull<Label>("%SmallUltimateNameLabel");
            _bigUltimateNameLabel = GetNodeOrNull<Label>("%BigUltimateNameLabel");
            _smallUltimateIcon = GetNodeOrNull<TextureRect>("Ultimate&SpellPanel/SmallUltimateCard/CardIcon");
            _bigUltimateIcon = GetNodeOrNull<TextureRect>("Ultimate&SpellPanel/BigUltimateCard/CardIcon");
            _smallUltimateManaLabel = GetNodeOrNull<Label>("%SmallUltimateManaLabel");
            _bigUltimateManaLabel = GetNodeOrNull<Label>("%BigUltimateManaLabel");
            if (_smallUltimateTitleLabel != null)
            {
                _smallUltimateTitleLabel.Text = "Q";
            }

            if (_bigUltimateTitleLabel != null)
            {
                _bigUltimateTitleLabel.Text = "E";
            }

            // 头像直接使用主场景中的真实 Cirno 实例，只移动这个子视口摄像机。
            // SubViewport 不启用独立 World3D，因此同时渲染当前游戏场景。
            _portraitCamera = GetNodeOrNull<Camera3D>("%PortraitCamera");
            if (_portraitCamera != null)
            {
                // 头像只排除完美冻结的巨大冲击波层，避免冲击波从相机内部糊成白雾；
                // 主摄像机仍为默认 CullMask，主画面中的冲击波不受影响。
                _portraitCamera.CullMask = 0xFFFFF & ~PerfectFreezeSpell.PortraitExcludedVfxLayer;
            }
        }

        public override void _Process(double delta)
        {
            if (_player == null || !IsInstanceValid(_player))
            {
                _player = GetTree().GetFirstNodeInGroup("player") as PlayerController;
                if (_player == null)
                {
                    return;
                }

                _portraitSkeleton = _player.FindChild("Skeleton3D", true, false) as Skeleton3D;
                _portraitHeadBone = _portraitSkeleton != null ? _portraitSkeleton.FindBone("J_Bip_C_Head") : -1;
                _barsInitialized = false;
                _lastSpellSwitchSerial = _player.SpellSwitchSerial;
                if (_spellWheel != null)
                {
                    _spellWheelTargetDegrees = SpellWheelAnimation.SnapAngle(_spellWheel.RotationDegrees);
                }
            }
            UpdateVitals(delta);
            UpdateUltimateCards();
            UpdateSpellWheel();
            UpdateSpellWheelCards();
            UpdateActionPanelFade();
            UpdatePortraitCamera((float)delta);
        }

        private void UpdateVitals(double delta)
        {
            if (_player == null)
            {
                return;
            }

            var dt = (float)delta;
            var maxHealth = Mathf.Max(_player.MaxHealth, 0.001f);
            var maxMana = Mathf.Max(_player.MaxMana, 0.001f);

            if (!_barsInitialized)
            {
                _displayedHealth = _player.Health;
                _displayedMana = _player.Mana;
                _barsInitialized = true;
            }
            else
            {
                // 血量/灵力条按“整条走完约 0.34s / 0.26s”的速度平滑变化
                _displayedHealth = Mathf.MoveToward(_displayedHealth, _player.Health, dt * maxHealth / HealthBarSmoothTime);
                _displayedMana = Mathf.MoveToward(_displayedMana, _player.Mana, dt * maxMana / ManaBarSmoothTime);
            }

            _displayedHealth = Mathf.Clamp(_displayedHealth, 0f, maxHealth);
            _displayedMana = Mathf.Clamp(_displayedMana, 0f, maxMana);

            if (_healthBar != null)
            {
                _healthBar.MaxValue = maxHealth;
                _healthBar.Value = _displayedHealth;
            }

            if (_manaBar != null)
            {
                _manaBar.MaxValue = maxMana;
                _manaBar.Value = _displayedMana;
            }

            if (_healthValueLabel != null)
            {
                _healthValueLabel.Text = $"{Mathf.CeilToInt(Mathf.Max(0f, _player.Health))}/{Mathf.CeilToInt(_player.MaxHealth)}";
            }

            if (_manaValueLabel != null)
            {
                _manaValueLabel.Text = $"{Mathf.CeilToInt(Mathf.Max(0f, _player.Mana))}/{Mathf.CeilToInt(_player.MaxMana)}";
            }

            if (_powerValueLabel != null)
            {
                _powerValueLabel.Text = $"{_player.Power:0.00} / 4.00";
                var powerColor = _player.Power + 0.0001f < _player.CurrentSpellPowerCost
                    ? new Color(0.82f, 0.24f, 0.2f, 1f)
                    : _player.Power > PlayerController.MaxPower
                        ? new Color(0.78f, 0.52f, 0.08f, 1f)
                        : Colors.White;
                _powerValueLabel.Modulate = powerColor;
            }

            if (_itemCountLabel != null)
            {
                _itemCountLabel.Text = $"×{Mathf.CeilToInt(_player.ItemCharges)}";
            }

            if (_weaponLabel != null && GameState.Instance != null)
            {
                _weaponLabel.Text = $"{GameState.Instance.RangedWeapon} + {GameState.Instance.MeleeWeapon}";
            }
        }

        /// <summary>
        private void UpdateUltimateCards()
        {
            if (_player == null)
            {
                return;
            }

            var smallCost = UltimateCatalog.Get(_player.SmallUltimateId)?.ManaCost ?? 0f;
            var bigCost = UltimateCatalog.Get(_player.BigUltimateId)?.ManaCost ?? 0f;
            UpdateUltimateCardSlot(
                _smallUltimateCard,
                _smallUltimateNameLabel,
                _smallUltimateIcon,
                _smallUltimateManaLabel,
                _player.SmallUltimateId,
                ref _lastSmallUltimateId,
                smallCost,
                _player.Mana >= smallCost || _player.IsFreezingMistChanneling,
                false);
            UpdateUltimateCardSlot(
                _bigUltimateCard,
                _bigUltimateNameLabel,
                _bigUltimateIcon,
                _bigUltimateManaLabel,
                _player.BigUltimateId,
                ref _lastBigUltimateId,
                bigCost,
                _player.Mana >= bigCost,
                _player.IsUltimateCharging);
        }

        private static void UpdateUltimateCardSlot(
            Control? card,
            Label? nameLabel,
            TextureRect? icon,
            Label? manaLabel,
            string id,
            ref string lastId,
            float manaCost,
            bool canAfford,
            bool charging)
        {
            var definition = UltimateCatalog.Get(id);
            if (id != lastId || lastId.Length == 0)
            {
                lastId = id;
                if (definition != null)
                {
                    if (nameLabel != null)
                    {
                        nameLabel.Text = definition.DisplayName;
                    }

                    if (icon != null)
                    {
                        var texture = GD.Load<Texture2D>(definition.IconPath);
                        if (texture != null)
                        {
                            icon.Texture = texture;
                        }
                    }

                    if (card != null)
                    {
                        var tooltip = $"{definition.DisplayName}\n{definition.Description}\n消耗 {definition.ManaCost:0} 灵力";
                        if (definition.ManaDrainPerSecond > 0.0001f)
                        {
                            tooltip += $"\n按住持续消耗 {definition.ManaDrainPerSecond:0.#} 灵力值/s";
                        }

                        card.TooltipText = tooltip;
                    }
                }
                else if (nameLabel != null)
                {
                    nameLabel.Text = "未装备";
                }
            }

            if (manaLabel != null)
            {
                var drainPerSecond = definition?.ManaDrainPerSecond ?? 0f;
                manaLabel.Visible = true;
                if (charging)
                {
                    manaLabel.AddThemeFontSizeOverride("font_size", 18);
                    manaLabel.Text = "蓄";
                }
                else if (drainPerSecond > 0.0001f)
                {
                    // 小卡片内分两行显示固定消耗和按住期间的实际净消耗速度。
                    manaLabel.AddThemeFontSizeOverride("font_size", 10);
                    manaLabel.Text = $"灵{manaCost:0}\n{drainPerSecond:0.#}灵力值/s";
                }
                else
                {
                    manaLabel.AddThemeFontSizeOverride("font_size", 18);
                    manaLabel.Text = $"灵{manaCost:0}";
                }

                manaLabel.Modulate = charging || canAfford
                    ? Colors.White
                    : new Color(1f, 0.55f, 0.45f, 1f);
            }

            var iconAlpha = charging ? 0.9f : (canAfford ? 1f : 0.38f);
            if (icon != null)
            {
                icon.Modulate = new Color(1f, 1f, 1f, iconAlpha);
            }

            if (nameLabel != null)
            {
                nameLabel.Modulate = new Color(1f, 1f, 1f, charging || canAfford ? 1f : 0.58f);
            }
        }

        /// 按下Ctrl切换符卡时，让雪花轮盘顺时针转一格（6分支→60°）。
        /// 目标角度按逻辑档位绝对累计，连续快速按下时不会因中断动画而停在半格角。
        /// </summary>
        private void UpdateSpellWheel()
        {
            if (_player == null || _spellWheel == null)
            {
                return;
            }

            var serial = _player.SpellSwitchSerial;
            if (serial == _lastSpellSwitchSerial)
            {
                return;
            }

            _lastSpellSwitchSerial = serial;

            // 轮盘目标对应当前符卡槽位（0..5）；卡片显示在分支上后，
            // 单张符卡也不应再脱离指针空转。
            var spellCount = GameState.Instance?.Spells?.Length ?? 0;
            if (spellCount > 0)
            {
                var slot = Mathf.PosMod(_player.CurrentSpellSlotIndex, 6);
                var slotAngle = slot * SpellWheelAnimation.SlotDegrees;
                var turns = Mathf.Round((_spellWheelTargetDegrees - slotAngle) / 360f);
                _spellWheelTargetDegrees = slotAngle + turns * 360f;
            }

            var remaining = Mathf.Abs(_spellWheelTargetDegrees - _spellWheel.RotationDegrees);
            var duration = SpellWheelAnimation.TurnDuration(remaining);
            _spellWheelTween = SpellWheelAnimation.Play(
                _spellWheel,
                _spellWheelTween,
                _spellWheelTargetDegrees,
                duration);
        }

        private void UpdateSpellWheelCards()
        {
            if (_spellWheel == null || _spellWheelCardsRoot == null)
            {
                return;
            }

            var slots = GameState.Instance?.SpellSlots ?? System.Array.Empty<string>();
            var signature = string.Join("|", slots);
            if (signature != _spellWheelCardsSignature)
            {
                _spellWheelCardsSignature = signature;
                RebuildSpellWheelCards(slots);
            }

            var center = new Vector2(150f, 150f);
            var radius = 96f;
            var wheelAngle = Mathf.DegToRad(_spellWheel.RotationDegrees);
            foreach (var child in _spellWheelCardsRoot.GetChildren())
            {
                if (child is not TextureRect card)
                {
                    continue;
                }

                // 按固定槽位放置；空槽仍然保留角度间隔。卡牌沿轮盘轨道移动但自身保持正向。
                var slotIndex = card.HasMeta("spellSlot") ? (int)card.GetMeta("spellSlot") : 0;
                var angle = Mathf.Pi * 0.5f - slotIndex * Mathf.Tau / 6f + wheelAngle;
                card.Position = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius - card.Size * 0.5f;
                card.RotationDegrees = 0f;
            }
        }

        private void RebuildSpellWheelCards(string[] slots)
        {
            foreach (var child in _spellWheelCardsRoot.GetChildren())
            {
                _spellWheelCardsRoot.RemoveChild(child);
                child.QueueFree();
            }

            var cardFrame = GD.Load<Texture2D>("res://gameAsset/textures/ui/panels/panel_spellcard.png");
            var cardFlowMaterial = GD.Load<Material>("res://gameAsset/materials/ui/spellCardEdgeFlow.tres");
            var snowflake = GD.Load<Texture2D>("res://gameAsset/textures/ui/icons/icon_snowflake.png");
            for (var i = 0; i < slots.Length && i < 6; i++)
            {
                if (string.IsNullOrEmpty(slots[i]))
                {
                    continue;
                }

                var card = new TextureRect
                {
                    Texture = cardFrame,
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    Size = new Vector2(52f, 72f),
                    ClipContents = true,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    Material = cardFlowMaterial,
                };

                if (snowflake != null)
                {
                    var icon = new TextureRect
                    {
                        Texture = snowflake,
                        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                        StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                        Position = new Vector2(15f, 14f),
                        Size = new Vector2(22f, 22f),
                        MouseFilter = Control.MouseFilterEnum.Ignore,
                    };
                    card.AddChild(icon);
                }

                card.SetMeta("spellSlot", i);

                var nameLabel = new Label
                {
                    Text = SpellDisplayName(slots[i]),
                    Position = new Vector2(0f, 47f),
                    Size = new Vector2(52f, 23f),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                    ClipText = true,
                };
                nameLabel.AddThemeFontSizeOverride("font_size", 10);
                nameLabel.AddThemeColorOverride("font_color", new Color(0.054902f, 0.172549f, 0.368627f));
                card.AddChild(nameLabel);
                _spellWheelCardsRoot.AddChild(card);
            }
        }

        private static string SpellDisplayName(string spellId) => spellId switch
        {
            "iceShardBurst" => "冰晶爆发",
            "perfectFreeze" => "完美冻结",
            "none" => "未装备",
            _ => spellId,
        };

        /// <summary>
        /// 潜行或被击晕时，把武器、道具和必杀技相关 HUD 淡到接近全透明，
        /// 让玩家能看清场景；状态结束后平滑恢复。
        /// </summary>
        private void UpdateActionPanelFade()
        {
            if (_player == null)
            {
                return;
            }

            var dimmed = _player.IsSneaking || _player.IsDazed;
            if (dimmed == _actionPanelsDimmed)
            {
                return;
            }

            _actionPanelsDimmed = dimmed;
            var targetAlpha = dimmed ? SneakDazedPanelAlpha : 1f;
            var duration = dimmed ? PanelFadeDuration : PanelRestoreDuration;

            _actionPanelFadeTween?.Kill();
            _actionPanelFadeTween = CreateTween().SetParallel(true);
            _actionPanelFadeTween.SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            FadePanel(_itemPanel, targetAlpha, duration);
            FadePanel(_weaponPanel, targetAlpha, duration);
            FadePanel(_ultimatePanel, targetAlpha, duration);
        }

        private void FadePanel(CanvasItem panel, float targetAlpha, float duration)
        {
            if (panel == null || !IsInstanceValid(panel))
            {
                return;
            }

            _actionPanelFadeTween.TweenProperty(panel, "modulate:a", targetAlpha, duration);
        }

        private void UpdatePortraitCamera(float delta)
        {
            if (_portraitCamera == null || _portraitSkeleton == null || _portraitHeadBone < 0)
            {
                return;
            }

            var skeletonGlobal = _portraitSkeleton.GlobalTransform;
            var headPose = _portraitSkeleton.GetBoneGlobalPose(_portraitHeadBone);
            var hasSpell = _player != null && _player.IsSpellActionActive;
            var spellId = hasSpell ? _player.CurrentSpellCastId : string.Empty;

            if (!_portraitCameraInitialized)
            {
                ReadNormalPortraitTarget(skeletonGlobal, headPose, out var initialFocus, out var initialOffset, out var initialRotation);
                SetPortraitCameraCurrent(initialFocus, initialOffset, initialRotation, PortraitDefaultFov);
                _portraitCameraInitialized = true;
                _portraitCameraState = PortraitCameraState.Normal;
            }

            var spellStarted = hasSpell && !string.IsNullOrEmpty(spellId) &&
                (_portraitCameraState == PortraitCameraState.Normal ||
                 _portraitCameraState == PortraitCameraState.Returning ||
                 ((_portraitCameraState == PortraitCameraState.EnteringSpell || _portraitCameraState == PortraitCameraState.HoldingSpell) &&
                  _portraitSpellId != spellId));
            if (spellStarted)
            {
                BeginPortraitSpellCamera(spellId, skeletonGlobal, headPose);
            }

            if (!hasSpell &&
                (_portraitCameraState == PortraitCameraState.EnteringSpell || _portraitCameraState == PortraitCameraState.HoldingSpell))
            {
                BeginPortraitReturnTransition();
            }

            switch (_portraitCameraState)
            {
                case PortraitCameraState.Normal:
                    // 非符卡状态：位置和旋转即时跟随真实头部，不做插值延迟。
                    ReadNormalPortraitTarget(skeletonGlobal, headPose, out var normalFocus, out var normalOffset, out var normalRotation);
                    SetPortraitCameraCurrent(normalFocus, normalOffset, normalRotation, PortraitDefaultFov);
                    break;

                case PortraitCameraState.EnteringSpell:
                    _portraitTransitionElapsed += Mathf.Max(delta, 0f);
                    var enterProgress = SmoothPortraitTransition(_portraitTransitionElapsed / PortraitSpellEnterDuration);
                    BlendPortraitCamera(_portraitSpellFocus, _portraitSpellOffset, _portraitSpellRotation, _portraitSpellFov, enterProgress);
                    if (enterProgress >= 1f)
                    {
                        SetPortraitCameraCurrent(_portraitSpellFocus, _portraitSpellOffset, _portraitSpellRotation, _portraitSpellFov);
                        _portraitCameraState = PortraitCameraState.HoldingSpell;
                    }
                    break;

                case PortraitCameraState.HoldingSpell:
                    SetPortraitCameraCurrent(_portraitSpellFocus, _portraitSpellOffset, _portraitSpellRotation, _portraitSpellFov);
                    break;

                case PortraitCameraState.Returning:
                    ReadNormalPortraitTarget(skeletonGlobal, headPose, out var returnFocus, out var returnOffset, out var returnRotation);
                    _portraitTransitionElapsed += Mathf.Max(delta, 0f);
                    var returnProgress = SmoothPortraitTransition(_portraitTransitionElapsed / PortraitSpellReturnDuration);
                    BlendPortraitCamera(returnFocus, returnOffset, returnRotation, PortraitDefaultFov, returnProgress);
                    if (returnProgress >= 1f)
                    {
                        SetPortraitCameraCurrent(returnFocus, returnOffset, returnRotation, PortraitDefaultFov);
                        _portraitCameraState = PortraitCameraState.Normal;
                    }
                    break;
            }

            _portraitCamera.GlobalTransform = new Transform3D(
                new Basis(_portraitCameraCurrentRotation.Normalized()),
                _portraitCameraCurrentFocus + _portraitCameraCurrentOffset);
            _portraitCamera.Fov = _portraitCameraCurrentFov;
        }

        private static void ReadNormalPortraitTarget(
            Transform3D skeletonGlobal,
            Transform3D headPose,
            out Vector3 focus,
            out Vector3 offset,
            out Quaternion rotation)
        {
            focus = skeletonGlobal * headPose.Origin;
            var cameraBasis = (skeletonGlobal.Basis * headPose.Basis).Orthonormalized();
            offset = cameraBasis * new Vector3(0f, 0.1f, 1.35f);
            rotation = cameraBasis.GetRotationQuaternion();
        }

        private static float SmoothPortraitTransition(float t)
        {
            t = Mathf.Clamp(t, 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        private void BeginPortraitSpellCamera(string spellId, Transform3D skeletonGlobal, Transform3D headPose)
        {
            var spellBasis = (skeletonGlobal.Basis * headPose.Basis).Orthonormalized();
            if (!TryGetPortraitSpellCamera(spellId, out var localOffset, out var fov))
            {
                localOffset = new Vector3(0f, 0.1f, 1.35f);
                fov = PortraitDefaultFov;
            }

            _portraitSpellId = spellId;
            _portraitSpellFocus = skeletonGlobal * headPose.Origin;
            _portraitSpellOffset = spellBasis * localOffset;
            _portraitSpellRotation = spellBasis.GetRotationQuaternion();
            _portraitSpellFov = fov;
            CapturePortraitTransitionStart();
            _portraitTransitionElapsed = 0f;
            _portraitCameraState = PortraitCameraState.EnteringSpell;
        }

        private void BeginPortraitReturnTransition()
        {
            CapturePortraitTransitionStart();
            _portraitTransitionElapsed = 0f;
            _portraitCameraState = PortraitCameraState.Returning;
        }

        private void CapturePortraitTransitionStart()
        {
            _portraitTransitionStartFocus = _portraitCameraCurrentFocus;
            _portraitTransitionStartOffset = _portraitCameraCurrentOffset;
            _portraitTransitionStartRotation = _portraitCameraCurrentRotation;
            _portraitTransitionStartFov = _portraitCameraCurrentFov;
        }

        private void BlendPortraitCamera(Vector3 focus, Vector3 offset, Quaternion rotation, float fov, float t)
        {
            _portraitCameraCurrentFocus = _portraitTransitionStartFocus.Lerp(focus, t);
            _portraitCameraCurrentOffset = _portraitTransitionStartOffset.Slerp(offset, t);
            _portraitCameraCurrentRotation = _portraitTransitionStartRotation.Slerp(rotation, t).Normalized();
            _portraitCameraCurrentFov = Mathf.Lerp(_portraitTransitionStartFov, fov, t);
        }

        private void SetPortraitCameraCurrent(Vector3 focus, Vector3 offset, Quaternion rotation, float fov)
        {
            _portraitCameraCurrentFocus = focus;
            _portraitCameraCurrentOffset = offset;
            _portraitCameraCurrentRotation = rotation.Normalized();
            _portraitCameraCurrentFov = fov;
        }

        /// <summary>按符卡 id 取对应的头像机位；相对角色头部坐标系定义。</summary>
        private static bool TryGetPortraitSpellCamera(string spellId, out Vector3 localOffset, out float fov)
        {
            switch (spellId)
            {
                case "perfectFreeze":
                    localOffset = new Vector3(0f, 0.2f, 1.35f);
                    fov = 50f;
                    return true;
                case "iceShardBurst":
                    localOffset = new Vector3(0f, 0.18f, 1.45f);
                    fov = 44f;
                    return true;
                default:
                    localOffset = new Vector3(0f, 0.1f, 1.35f);
                    fov = PortraitDefaultFov;
                    return false;
            }
        }

    }
}
