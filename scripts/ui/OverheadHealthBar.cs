using Godot;
using CirnoSnowParty.Core;

namespace CirnoSnowParty.UI
{
    /// <summary>
    /// 角色头顶血条：跟随角色头部投影到屏幕，圆角卡通底板 + 渐变血条 +
    /// 当前/最大生命文字；低血量闪烁并随血量下降加速。
    /// 支持挂在 PlayerController 或 TrainingDummy 节点下。
    /// </summary>
    public partial class OverheadHealthBar : CanvasLayer
    {
        private const float BarWidth = 98f;
        private const float BarHeight = 26f;
        private const float HeadOffset = 1.85f;
        private const float LowHealthThreshold = 0.3f;
        private const float FillSmoothTime = 0.34f;
        private const float TrailDelay = 0.15f;
        private const float TrailDrainTime = 0.55f;

        private Node3D _target;
        private Gameplay.PlayerController _player;
        private Gameplay.TrainingDummy _dummy;
        private Control _barRoot;
        private ColorRect _barVisual;
        private Label _healthText;
        private ShaderMaterial _material;

        private float _displayedFill;
        private float _damageTrail;
        private float _trailDelayTimer;
        private bool _fillInitialized;
        private float _breathClock;

        public override void _Ready()
        {
            _target = GetParent() as Node3D;
            _player = GetParent() as Gameplay.PlayerController;
            _dummy = GetParent() as Gameplay.TrainingDummy;

            _barRoot = GetNodeOrNull<Control>("BarRoot");
            _barVisual = GetNodeOrNull<ColorRect>("BarRoot/BarVisual");
            _healthText = GetNodeOrNull<Label>("BarRoot/HealthText");

            if (_barRoot != null)
            {
                _barRoot.Size = new Vector2(BarWidth, BarHeight);
                _barRoot.MouseFilter = Control.MouseFilterEnum.Ignore;
            }

            if (_barVisual != null)
            {
                _barVisual.Position = Vector2.Zero;
                _barVisual.Size = new Vector2(BarWidth, BarHeight);
                _barVisual.MouseFilter = Control.MouseFilterEnum.Ignore;
                _material = _barVisual.Material as ShaderMaterial;
                if (_material != null)
                {
                    // 场景实例共享同一个材质资源，必须复制一份，避免多个血条互相覆盖 fill
                    _material = (ShaderMaterial)_material.Duplicate();
                    _barVisual.Material = _material;
                    _material.SetShaderParameter("bar_size", new Vector2(BarWidth, BarHeight));
                    _material.SetShaderParameter("corner_radius", 12f);
                    _material.SetShaderParameter("inner_inset", 2.2f);
                    _material.SetShaderParameter("fill", 1f);
                }
            }

            if (_healthText != null)
            {
                _healthText.Position = Vector2.Zero;
                _healthText.Size = new Vector2(BarWidth, BarHeight);
                _healthText.MouseFilter = Control.MouseFilterEnum.Ignore;
            }

            ApplyTeamColors();
            _displayedFill = GetHealthRatio();
            _damageTrail = _displayedFill;
            _fillInitialized = true;
            Visible = false;
        }

        private bool IsEnemyHealthBar()
        {
            if (_player != null)
            {
                if (_player.IsControllable)
                {
                    return false;
                }

                if (_player.IsTrainingDummy)
                {
                    return true;
                }

                var localSide = GameState.Instance != null ? GameState.Instance.TeamSide : 0;
                return _player.TeamSide != localSide;
            }

            // 木制训练假人视为敌方
            return _dummy != null;
        }

        private void ApplyTeamColors()
        {
            if (_material == null)
            {
                return;
            }

            if (IsEnemyHealthBar())
            {
                // 敌方：偏红色（加强渐变对比）
                _material.SetShaderParameter("fill_left", new Color(1f, 0.72f, 0.58f, 1f));
                _material.SetShaderParameter("fill_right", new Color(0.78f, 0.12f, 0.16f, 1f));
                _material.SetShaderParameter("low_fill_left", new Color(1f, 0.76f, 0.40f, 1f));
                _material.SetShaderParameter("low_fill_right", new Color(0.92f, 0.14f, 0.12f, 1f));
                _material.SetShaderParameter("trail_color", new Color(1f, 0.90f, 0.62f, 1f));
            }
            else
            {
                // 己方/队友：偏绿色（加强渐变对比）
                _material.SetShaderParameter("fill_left", new Color(0.82f, 1f, 0.78f, 1f));
                _material.SetShaderParameter("fill_right", new Color(0.18f, 0.68f, 0.36f, 1f));
                _material.SetShaderParameter("low_fill_left", new Color(0.88f, 1f, 0.66f, 1f));
                _material.SetShaderParameter("low_fill_right", new Color(0.22f, 0.72f, 0.28f, 1f));
                _material.SetShaderParameter("trail_color", new Color(0.94f, 1f, 0.58f, 1f));
            }
        }

        public override void _Process(double delta)
        {
            if (_target == null || !IsInstanceValid(_target))
            {
                Visible = false;
                return;
            }

            if (_player == null && _dummy == null)
            {
                Visible = false;
                return;
            }

            if (_dummy != null && _dummy.IsDead)
            {
                Visible = false;
                return;
            }

            var camera = GetViewport().GetCamera3D();
            if (camera == null)
            {
                Visible = false;
                return;
            }

            var worldPosition = _target.GlobalPosition + Vector3.Up * HeadOffset;
            if (camera.IsPositionBehind(worldPosition))
            {
                Visible = false;
                return;
            }

            var screenPosition = camera.UnprojectPosition(worldPosition);
            var viewportSize = GetViewport().GetVisibleRect().Size;
            if (screenPosition.X < -BarWidth || screenPosition.X > viewportSize.X + BarWidth ||
                screenPosition.Y < -BarHeight || screenPosition.Y > viewportSize.Y + BarHeight)
            {
                Visible = false;
                return;
            }

            Visible = true;
            if (_barRoot != null)
            {
                _barRoot.Position = new Vector2(
                    screenPosition.X - BarWidth * 0.5f,
                    screenPosition.Y - BarHeight - 2f);
            }

            var maxHealth = GetMaxHealth();
            var health = GetHealth();
            var ratio = maxHealth > 0f ? Mathf.Clamp(health / maxHealth, 0f, 1f) : 0f;

            if (!_fillInitialized)
            {
                _displayedFill = ratio;
                _damageTrail = ratio;
                _fillInitialized = true;
            }
            else
            {
                if (ratio < _displayedFill - 0.0001f)
                {
                    // 开始掉血：把掉血前的高度留给拖尾，并延迟开始收回
                    _damageTrail = Mathf.Max(_damageTrail, _displayedFill);
                    _trailDelayTimer = TrailDelay;
                }

                _displayedFill = Mathf.MoveToward(_displayedFill, ratio, (float)delta / FillSmoothTime);

                if (_trailDelayTimer > 0f)
                {
                    _trailDelayTimer = Mathf.Max(0f, _trailDelayTimer - (float)delta);
                }
                else
                {
                    _damageTrail = Mathf.MoveToward(_damageTrail, _displayedFill, (float)delta / TrailDrainTime);
                }

                _damageTrail = Mathf.Max(_damageTrail, _displayedFill);
            }

            if (_material != null)
            {
                _material.SetShaderParameter("fill", _displayedFill);
                _material.SetShaderParameter("trail", _damageTrail);
            }

            if (_healthText != null)
            {
                _healthText.Text = $"{Mathf.CeilToInt(Mathf.Max(0f, health))} / {Mathf.CeilToInt(Mathf.Max(0f, maxHealth))}";
            }

            UpdateLowHealthBreath(ratio, (float)delta);
        }

        private float GetHealth()
        {
            if (_player != null)
            {
                return _player.Health;
            }

            return _dummy != null ? _dummy.Health : 0f;
        }

        private float GetMaxHealth()
        {
            if (_player != null)
            {
                return _player.MaxHealth;
            }

            return _dummy != null ? _dummy.MaxHealth : 0f;
        }

        private float GetHealthRatio()
        {
            var maxHealth = GetMaxHealth();
            return maxHealth > 0f ? Mathf.Clamp(GetHealth() / maxHealth, 0f, 1f) : 0f;
        }

        private void UpdateLowHealthBreath(float ratio, float delta)
        {
            if (_material == null)
            {
                return;
            }

            var low = ratio > 0f && ratio <= LowHealthThreshold;
            if (!low)
            {
                _material.SetShaderParameter("breath", 1f);
                _breathClock = 0f;
                return;
            }

            // 呼吸速度随血量减少而加快：30% 时约 1.2Hz，接近 0 时约 3.6Hz
            var severity = 1f - Mathf.Clamp(ratio / LowHealthThreshold, 0f, 1f);
            var frequency = Mathf.Lerp(1.2f, 3.6f, severity);
            _breathClock += delta * frequency;
            var pulse = 0.5f + 0.5f * Mathf.Sin(_breathClock * Mathf.Tau);
            // 只让内部血条柔和呼吸，面板和文字保持稳定
            _material.SetShaderParameter("breath", pulse);
        }
    }
}
