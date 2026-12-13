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
