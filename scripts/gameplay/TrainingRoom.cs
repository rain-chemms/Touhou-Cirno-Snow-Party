using Godot;
using CirnoSnowParty.Core;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>训练室：生成角色与训练人偶，ESC 返回角色选择。</summary>
    public partial class TrainingRoom : Node3D
    {
        private Label _loadoutLabel;
        private PlayerController _botDummy;
        private TrainingBot _bot;
        private Button _botAttackButton;
        private Button _botMoveButton;
        private Button _botChargeButton;
        private Button _botResetButton;
        private Button _botRangedButton;
        private Button _botMeleeButton;
        private Button _botSpellButton;

        private static readonly string[] BotRangedOptions = { "snowball", "snowMissile", "snowOfuda", "frostRay" };
        private static readonly string[] BotMeleeOptions = { "snowSword", "snowKnife" };
        private static readonly string[] BotSpellOptions = { "iceShardBurst", "none" };

        private string _botRanged;
        private string _botMelee;
        private string _botSpell;

        public override void _Ready()
        {
            BuildMeshColliders();
            _loadoutLabel = GetNodeOrNull<Label>("%LoadoutLabel");
            if (_loadoutLabel != null && GameState.Instance != null)
            {
                _loadoutLabel.Text =
                    $"R: {GameState.Instance.RangedWeapon}   M: {GameState.Instance.MeleeWeapon}   Spell: {string.Join(", ", GameState.Instance.Spells)}";
            }

            SetupBotControls();
        }

        private void SetupBotControls()
        {
            _botDummy = GetNodeOrNull<PlayerController>("TrainingCirnoDummy");
            _bot = GetNodeOrNull<TrainingBot>("TrainingCirnoDummy/Bot");
            if (_botDummy == null || _bot == null)
            {
                return;
            }

            var botRail = GetNodeOrNull<Control>("PauseMenu/Root/Panel/BotRail");
            var botReserve = GetNodeOrNull<Control>("PauseMenu/Root/Panel/Content/BotReserve");
            if (botRail != null)
            {
                botRail.Visible = true;
            }

            if (botReserve != null)
            {
                botReserve.Visible = true;
            }

            _botAttackButton = botRail?.GetNodeOrNull<Button>("AttackToggle");
            _botMoveButton = botRail?.GetNodeOrNull<Button>("MoveToggle");
            _botChargeButton = botRail?.GetNodeOrNull<Button>("ChargeToggle");
            _botResetButton = botRail?.GetNodeOrNull<Button>("ResetButton");
            _botRangedButton = botRail?.GetNodeOrNull<Button>("RangedCycle");
            _botMeleeButton = botRail?.GetNodeOrNull<Button>("MeleeCycle");
            _botSpellButton = botRail?.GetNodeOrNull<Button>("SpellCycle");

            if (_botAttackButton != null) _botAttackButton.Pressed += OnBotAttackToggled;
            if (_botMoveButton != null) _botMoveButton.Pressed += OnBotMoveToggled;
            if (_botChargeButton != null) _botChargeButton.Pressed += OnBotChargeToggled;
            if (_botResetButton != null) _botResetButton.Pressed += OnBotResetPressed;
            if (_botRangedButton != null) _botRangedButton.Pressed += OnBotRangedPressed;
            if (_botMeleeButton != null) _botMeleeButton.Pressed += OnBotMeleePressed;
            if (_botSpellButton != null) _botSpellButton.Pressed += OnBotSpellPressed;

            _botRanged = PickOption(BotRangedOptions, GameState.Instance?.RangedWeapon);
            _botMelee = PickOption(BotMeleeOptions, GameState.Instance?.MeleeWeapon);
            _botSpell = PickOption(BotSpellOptions, GameState.Instance?.Spells is { Length: > 0 } spells ? spells[0] : "iceShardBurst");
            _bot.SetLoadout(_botRanged, _botMelee, _botSpell);
            RefreshBotPanel();
        }

        private static string PickOption(string[] options, string preferred)
        {
            foreach (var option in options)
            {
                if (option == preferred)
                {
                    return option;
                }
            }

            return options.Length > 0 ? options[0] : string.Empty;
        }

        private static string NextOption(string[] options, string current)
        {
            var index = System.Array.IndexOf(options, current);
            return options.Length == 0 ? string.Empty : options[(index + 1 + options.Length) % options.Length];
        }

        private static string RangedLabel(string id) => id switch
        {
            "snowball" => "雪球",
            "snowMissile" => "冰锥弹",
            "snowOfuda" => "雪符",
            "frostRay" => "冰冻射线",
            _ => id,
        };

        private static string MeleeLabel(string id) => id switch
        {
            "snowSword" => "雪剑",
            "snowKnife" => "冰刃",
            _ => id,
        };

        private static string SpellLabel(string id) => id switch
        {
            "iceShardBurst" => "冰晶爆发",
            "none" => "无",
            _ => id,
        };

        private void OnBotAttackToggled()
        {
            _bot.AttackEnabled = !_bot.AttackEnabled;
            RefreshBotPanel();
        }

        private void OnBotMoveToggled()
        {
            _bot.MoveEnabled = !_bot.MoveEnabled;
            RefreshBotPanel();
        }

        private void OnBotChargeToggled()
        {
            _bot.ChargedAttackEnabled = !_bot.ChargedAttackEnabled;
            RefreshBotPanel();
        }

        private void OnBotResetPressed()
        {
            _botDummy.ResetToHome();
            _bot.ResetState();
        }

        private void OnBotRangedPressed()
        {
            _botRanged = NextOption(BotRangedOptions, _botRanged);
            _bot.SetLoadout(_botRanged, _botMelee, _botSpell);
            RefreshBotPanel();
        }

        private void OnBotMeleePressed()
        {
            _botMelee = NextOption(BotMeleeOptions, _botMelee);
            _bot.SetLoadout(_botRanged, _botMelee, _botSpell);
            RefreshBotPanel();
        }

        private void OnBotSpellPressed()
        {
            _botSpell = NextOption(BotSpellOptions, _botSpell);
            _bot.SetLoadout(_botRanged, _botMelee, _botSpell);
            RefreshBotPanel();
        }

        private void RefreshBotPanel()
        {
            if (_botAttackButton != null)
            {
                _botAttackButton.Text = $"人偶攻击：{(_bot.AttackEnabled ? "开" : "关")}";
            }

            if (_botMoveButton != null)
            {
                _botMoveButton.Text = $"人偶移动跳跃：{(_bot.MoveEnabled ? "开" : "关")}";
            }

            if (_botChargeButton != null)
            {
                _botChargeButton.Text = $"人偶蓄力攻击：{(_bot.ChargedAttackEnabled ? "开" : "关")}";
            }

            if (_botRangedButton != null)
            {
                _botRangedButton.Text = $"远程武器：{RangedLabel(_botRanged)}";
            }

            if (_botMeleeButton != null)
            {
                _botMeleeButton.Text = $"近战武器：{MeleeLabel(_botMelee)}";
            }

            if (_botSpellButton != null)
            {
                _botSpellButton.Text = $"符卡：{SpellLabel(_botSpell)}";
            }
        }

        /// <summary>用装饰物自身网格生成 MeshCollider（三角网碰撞），替换掉粗略的圆柱/球体。</summary>
        private void BuildMeshColliders()
        {
            foreach (var child in GetChildren())
            {
                // 移除旧的粗略碰撞
                var old = child.GetNodeOrNull<Node3D>("PropCol");
                if (old != null)
                {
                    old.QueueFree();
                }

                if (!child.Name.ToString().StartsWith("Prop"))
                {
                    continue;
                }

                var body = new StaticBody3D { Name = "MeshBody" };
                child.AddChild(body);

                foreach (var node in child.FindChildren("*", "MeshInstance3D", true, false))
                {
                    if (node is not MeshInstance3D meshInstance || meshInstance.Mesh == null)
                    {
                        continue;
                    }

                    var shape = meshInstance.Mesh.CreateTrimeshShape();
                    if (shape == null)
                    {
                        continue;
                    }

                    var collision = new CollisionShape3D { Shape = shape };
                    body.AddChild(collision);
                }
            }
        }

        private void SpawnCharacter()
        {
            var scene = GD.Load<PackedScene>("res://scenes/characters/cirno.tscn");
            if (scene == null)
            {
                return;
            }

            var cirno = scene.Instantiate<Node3D>();
            cirno.Name = "Cirno";
            cirno.Position = new Vector3(0f, 0f, 4f);
            cirno.RotationDegrees = new Vector3(0f, 180f, 0f);
            AddChild(cirno);
        }

        public override void _UnhandledInput(InputEvent @event)
        {
            if (@event.IsActionPressed("ui_cancel"))
            {
                OnExit();
                GetViewport().SetInputAsHandled();
            }
        }

        public void OnExit()
        {
            GameState.GoTo("res://scenes/ui/screens/characterSelect.tscn");
        }
    }
}
