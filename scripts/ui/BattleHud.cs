using Godot;
using CirnoSnowParty.Gameplay;

namespace CirnoSnowParty.UI
{
    /// <summary>战斗 HUD：每帧从玩家节点读取生命/灵力/耐力并刷新界面。</summary>
    public partial class BattleHud : Control
    {
        private PlayerController _player;
        private ProgressBar _healthBar;
        private ProgressBar _manaBar;
        private Label _loadoutLabel;

        public override void _Ready()
        {
            var bars = FindChildren("*", "ProgressBar", true, false);
            if (bars.Count > 0 && bars[0] is ProgressBar hp)
            {
                _healthBar = hp;
            }

            if (bars.Count > 1 && bars[1] is ProgressBar sp)
            {
                _manaBar = sp;
            }

            var labels = FindChildren("*", "Label", true, false);
            foreach (var node in labels)
            {
                if (node is Label label && label.Text.StartsWith("R:"))
                {
                    _loadoutLabel = label;
                    break;
                }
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
            }

            if (_healthBar != null)
            {
                _healthBar.MaxValue = _player.MaxHealth;
                _healthBar.Value = _player.Health;
            }

            if (_manaBar != null)
            {
                _manaBar.MaxValue = _player.MaxMana;
                _manaBar.Value = _player.Mana;
            }

            if (_loadoutLabel != null)
            {
                var state = CirnoSnowParty.Core.GameState.Instance;
                if (state != null)
                {
                    _loadoutLabel.Text = $"R: {state.RangedWeapon}   M: {state.MeleeWeapon}   MP: {_player.Mana:0}   STA: {_player.Stamina:0}";
                }
            }
        }
    }
}
