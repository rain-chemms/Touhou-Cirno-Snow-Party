using Godot;

namespace CirnoSnowParty.Core
{
    /// <summary>全局游戏状态：当前会话的武器 / 符卡 / 模式，以及场景切换。</summary>
    public partial class GameState : Node
    {
        public static GameState Instance { get; private set; }

        public string RangedWeapon { get; set; } = "snowball";
        public string MeleeWeapon { get; set; } = "snowSword";
        public string MapId { get; set; } = "hakureiShrine";
        public string[] Spells { get; set; } = { "iceShardBurst" };
        public string Mode { get; set; } = "training";

        /// <summary>进入房间时是否显示左右玩家列表（8v8）。</summary>
        public bool ShowRoomPlayerPanels { get; set; }

        /// <summary>从地图选择返回主菜单时，是否需要直接打开模式选择层。</summary>
        public bool ReturnToModeSelect { get; set; }

        public override void _Ready()
        {
            Instance = this;
            CirnoSnowParty.Localization.LocaleManager.Bootstrap();
            ProcessMode = ProcessModeEnum.Always;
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
