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
        private Label _smallUltimateNameLabel;
        private Label _bigUltimateNameLabel;
        private TextureRect _smallUltimateIcon;
        private TextureRect _bigUltimateIcon;
        private TextureRect _spellWheel;
        private Tween _spellWheelTween;
        private int _lastSpellSwitchSerial;
        private float _spellWheelTargetDegrees;
        private CanvasItem _itemPanel;
        private CanvasItem _weaponPanel;
        private CanvasItem _ultimatePanel;
        private Tween _actionPanelFadeTween;
        private bool _actionPanelsDimmed;

        private const float HealthBarSmoothTime = 0.34f;
        private const float ManaBarSmoothTime = 0.26f;
        private const float SpellWheelSlotDegrees = 60f;
        private const float SpellWheelMinTurnTime = 0.22f;
        private const float SpellWheelMaxTurnTime = 0.45f;
        private const float SneakDazedPanelAlpha = 0.1f;
        private const float PanelFadeDuration = 0.24f;
        private const float PanelRestoreDuration = 0.2f;

        private AnimationPlayer _portraitAnim;
        private AnimationPlayer _playerAnim;
        private Camera3D _portraitCamera;
        private Skeleton3D _portraitSkeleton;
        private int _portraitHeadBone = -1;
        private string _spellSignature = string.Empty;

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
            _smallUltimateNameLabel = GetNodeOrNull<Label>("%SmallUltimateNameLabel");
            _bigUltimateNameLabel = GetNodeOrNull<Label>("%BigUltimateNameLabel");
            _smallUltimateIcon = GetNodeOrNull<TextureRect>("Ultimate&SpellPanel/SmallUltimateCard/CardIcon");
            _bigUltimateIcon = GetNodeOrNull<TextureRect>("Ultimate&SpellPanel/BigUltimateCard/CardIcon");
            _spellWheel = GetNodeOrNull<TextureRect>("Ultimate&SpellPanel/SpellWheelPanel/SpellWheel");
            if (_spellWheel != null)
            {
                _spellWheel.PivotOffset = _spellWheel.Size * 0.5f;
                _spellWheelTargetDegrees = SnapSpellWheelAngle(_spellWheel.RotationDegrees);
            }

            _itemPanel = GetNodeOrNull<CanvasItem>("ItemPanel");
            _weaponPanel = GetNodeOrNull<CanvasItem>("WeaponPanel");
            _ultimatePanel = GetNodeOrNull<CanvasItem>("Ultimate&SpellPanel");

            var portraitModel = GetNodeOrNull<Node3D>("%PortraitModel");
            _portraitAnim = portraitModel?.FindChild("AnimationPlayer", true, false) as AnimationPlayer;
            _portraitSkeleton = portraitModel?.FindChild("Skeleton3D", true, false) as Skeleton3D;
            _portraitCamera = GetNodeOrNull<Camera3D>("%PortraitCamera");
            if (_portraitSkeleton != null)
            {
                _portraitHeadBone = _portraitSkeleton.FindBone("J_Bip_C_Head");
            }

            if (_portraitAnim != null && _portraitAnim.HasAnimation("Idle"))
            {
                _portraitAnim.Play("Idle");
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

                _playerAnim = null;
                _barsInitialized = false;
                _lastSpellSwitchSerial = _player.SpellSwitchSerial;
                _spellSignature = string.Empty;
                if (_spellWheel != null)
                {
                    _spellWheelTargetDegrees = SnapSpellWheelAngle(_spellWheel.RotationDegrees);
                }
            }

            UpdateVitals(delta);
            UpdateSpellCards();
            UpdateSpellWheel();
            UpdateActionPanelFade();
            UpdatePortraitAnimation();
            UpdatePortraitCamera();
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

        private void UpdateSpellCards()
        {
            var spells = GameState.Instance?.Spells;
            var index = _player != null ? _player.CurrentSpellIndex : 0;
            var currentId = _player != null
                ? _player.CurrentSpellId
                : spells is { Length: > 0 } ? spells[0] : "none";
            var nextId = "none";
            if (spells is { Length: > 1 })
            {
                nextId = spells[Mathf.PosMod(index + 1, spells.Length)];
            }

            var signature = $"{(spells == null ? string.Empty : string.Join("|", spells))}#{index}#{currentId}#{nextId}";
            if (signature == _spellSignature)
            {
                return;
            }

            _spellSignature = signature;

            if (_smallUltimateNameLabel != null)
            {
                _smallUltimateNameLabel.Text = SpellDisplayName(currentId);
            }

            if (_bigUltimateNameLabel != null)
            {
                _bigUltimateNameLabel.Text = SpellDisplayName(nextId);
            }

            if (_smallUltimateIcon != null)
            {
                _smallUltimateIcon.Modulate = currentId == "none" || string.IsNullOrEmpty(currentId)
                    ? new Color(1f, 1f, 1f, 0.45f)
                    : Colors.White;
            }

            if (_bigUltimateIcon != null)
            {
                _bigUltimateIcon.Modulate = nextId == "none" || string.IsNullOrEmpty(nextId)
                    ? new Color(1f, 1f, 1f, 0.45f)
                    : Colors.White;
            }
        }

        /// <summary>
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

            var steps = Mathf.Max(1, Mathf.Abs(serial - _lastSpellSwitchSerial));
            _lastSpellSwitchSerial = serial;
            var direction = _player.LastSpellSwitchDirection >= 0 ? 1 : -1;

            // 始终以绝对目标推进，而不是从当前动画角度再加一格；
            // 连按打断 Tween 时，最终也会精确落到 60° 的整数倍，指针与雪花分支对齐。
            _spellWheelTargetDegrees += SpellWheelSlotDegrees * steps * direction;
            var remaining = Mathf.Abs(_spellWheelTargetDegrees - _spellWheel.RotationDegrees);
            var duration = Mathf.Clamp(
                SpellWheelMinTurnTime + (remaining / SpellWheelSlotDegrees - 1f) * 0.06f,
                SpellWheelMinTurnTime,
                SpellWheelMaxTurnTime);

            _spellWheelTween?.Kill();
            _spellWheelTween = CreateTween();
            _spellWheelTween.SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            _spellWheelTween.TweenProperty(
                _spellWheel,
                "rotation_degrees",
                _spellWheelTargetDegrees,
                duration);
        }

        private static float SnapSpellWheelAngle(float degrees)
        {
            return Mathf.Round(degrees / SpellWheelSlotDegrees) * SpellWheelSlotDegrees;
        }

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

        private static string SpellDisplayName(string spellId) => spellId switch
        {
            "iceShardBurst" => "冰晶爆发",
            "none" => "未装备",
            _ => spellId,
        };

        private void UpdatePortraitCamera()
        {
            if (_portraitCamera == null || _portraitSkeleton == null || _portraitHeadBone < 0)
            {
                return;
            }

            // 跟随头部骨骼的位置和朝向：头部朝前时相机在脸前，击飞倒地脸朝上时相机也会绕到脸前，
            // 避免固定从世界 +Z 方向看进身体/裙底
            var skeletonGlobal = _portraitSkeleton.GlobalTransform;
            var headPose = _portraitSkeleton.GetBoneGlobalPose(_portraitHeadBone);
            var cameraLocalOffset = headPose.Basis * new Vector3(0f, 0.1f, 1.35f);
            var cameraWorldPosition = skeletonGlobal * (headPose.Origin + cameraLocalOffset);
            var cameraWorldBasis = (skeletonGlobal.Basis * headPose.Basis).Orthonormalized();
            _portraitCamera.GlobalTransform = new Transform3D(cameraWorldBasis, cameraWorldPosition);
        }

        private void UpdatePortraitAnimation()
        {
            if (_player == null || _portraitAnim == null)
            {
                return;
            }

            if (_playerAnim == null || !IsInstanceValid(_playerAnim))
            {
                _playerAnim = _player.FindChild("AnimationPlayer", true, false) as AnimationPlayer;
                if (_playerAnim == null)
                {
                    return;
                }
            }

            var animation = _playerAnim.CurrentAnimation;
            if (string.IsNullOrEmpty(animation) || !_portraitAnim.HasAnimation(animation))
            {
                return;
            }

            if (_portraitAnim.CurrentAnimation != animation)
            {
                _portraitAnim.Play(animation);
            }

            _portraitAnim.SpeedScale = _playerAnim.SpeedScale;
            _portraitAnim.Seek(_playerAnim.CurrentAnimationPosition, true);
        }
    }
}
