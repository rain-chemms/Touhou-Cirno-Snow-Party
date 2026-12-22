using Godot;

namespace CirnoSnowParty.Core
{
    /// <summary>全局游戏状态：当前会话的武器 / 符卡 / 模式，以及场景切换。</summary>
    public partial class GameState : Node
    {
        public static GameState Instance { get; private set; }

        public string RangedWeapon { get; set; } = "snowball";
        public string MeleeWeapon { get; set; } = "snowSword";
        /// <summary>小必杀技（Q）的装备 id；对应 策划案/必杀技设计/琪露诺/小必杀技。</summary>
        public string SmallUltimate { get; set; } = UltimateCatalog.DefaultSmallId;
        /// <summary>大必杀技（E）的装备 id；对应 策划案/必杀技设计/琪露诺/大必杀技。</summary>
        public string BigUltimate { get; set; } = UltimateCatalog.DefaultBigId;
        public string MapId { get; set; } = "hakureiShrine";
        public string[] Spells { get; set; } = { "iceShardBurst", "perfectFreeze" };

        /// <summary>符卡轮盘的六个固定位置；空字符串表示该位置没有符卡。</summary>
        public string[] SpellSlots { get; set; } = { "iceShardBurst", "perfectFreeze", "", "", "", "" };
        public string Mode { get; set; } = "training";

        public static string ModeTitle(string mode) => mode switch
        {
            "training" => "训练室",
            "knockout" => "团队击晕赛",
            "ffa" => "雪球乱斗",
            "capture" => "据点雪仗",
            _ => "训练室",
        };

        /// <summary>本地玩家在等待界面选择的阵营：0 = 我方，1 = 敌方。</summary>
        public int TeamSide { get; set; }

        /// <summary>本地玩家在等待界面的座位号（0~7）。</summary>
        public int TeamSeat { get; set; }

        private const string PlayerConfigPath = "user://player.cfg";
        private string _playerName = "无名妖怪";

        private string _ability = "操纵冰雪程度的能力";
        private string _race = "妖精";

        /// <summary>名片上的「能力」栏。</summary>
        public string Ability
        {
            get => _ability;
            set
            {
                var trimmed = (value ?? string.Empty).Trim();
                if (trimmed.Length == 0 || trimmed.Length > 20) return;
                _ability = trimmed;
                SavePlayerName();
            }
        }

        /// <summary>名片上的「种族」栏。</summary>
        public string Race
        {
            get => _race;
            set
            {
                var trimmed = (value ?? string.Empty).Trim();
                if (trimmed.Length == 0 || trimmed.Length > 12) return;
                _race = trimmed;
                SavePlayerName();
            }
        }

        /// <summary>头像图片路径（user:// 下的文件），空表示未设置。</summary>
        public string AvatarPath { get; private set; } = string.Empty;

        public void SetAvatarPath(string path)
        {
            AvatarPath = path ?? string.Empty;
            SavePlayerName();
        }

        /// <summary>联网时显示的玩家名（同房间允许重名）。</summary>
        public string PlayerName
        {
            get => _playerName;
            set
            {
                var trimmed = (value ?? string.Empty).Trim();
                if (trimmed.Length == 0)
                {
                    return;
                }

                if (trimmed.Length > 16)
                {
                    trimmed = trimmed.Substring(0, 16);
                }

                _playerName = trimmed;
                SavePlayerName();
            }
        }

        /// <summary>进入房间时是否显示左右玩家列表（8v8）。</summary>
        public bool ShowRoomPlayerPanels { get; set; }

        /// <summary>从地图选择返回主菜单时，是否需要直接打开模式选择层。</summary>
        /// <summary>从房间退出后，主菜单加载时直接打开「加入房间」面板。</summary>
        public bool ReturnToJoinPanel { get; set; }

        public bool ReturnToModeSelect { get; set; }

        public override void _Ready()
        {
            Instance = this;
            LoadPlayerName();
            CirnoSnowParty.Localization.LocaleManager.Bootstrap();
            ProcessMode = ProcessModeEnum.Always;
        }

        private void LoadPlayerName()
        {
            var config = new ConfigFile();
            if (config.Load(PlayerConfigPath) == Error.Ok)
            {
                var saved = config.GetValue("player", "name", _playerName).AsString();
                if (!string.IsNullOrWhiteSpace(saved))
                {
                    _playerName = saved.Trim();
                }

                AvatarPath = config.GetValue("player", "avatar", string.Empty).AsString();
                _ability = config.GetValue("player", "ability", _ability).AsString();
                _race = config.GetValue("player", "race", _race).AsString();
            }
        }

        private void SavePlayerName()
        {
            var config = new ConfigFile();
            config.SetValue("player", "name", _playerName);
            config.SetValue("player", "avatar", AvatarPath);
            config.SetValue("player", "ability", _ability);
            config.SetValue("player", "race", _race);
            config.Save(PlayerConfigPath);
        }

        public static void GoTo(string scenePath)
        {
            if (Instance == null)
            {
                return;
            }

            var transition = SceneTransition.Instance;
            if (transition != null)
            {
                transition.Play(scenePath);
            }
            else
            {
                Instance.GetTree().ChangeSceneToFile(scenePath);
            }
        }

        public static void QuitGame()
        {
            Instance?.GetTree().Quit();
        }
    }
}
