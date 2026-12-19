using Godot;

namespace CirnoSnowParty.Core
{
    /// <summary>
    /// 符卡释放瞬间的全局顿帧：将游戏时钟暂停几帧，冻结角色、AI、弹幕与动画。
    /// 符卡播报的 Tween 会忽略时间缩放，因此播报动画在顿帧期间仍会继续播放。
    /// </summary>
    public static class SpellCastHitStop
    {
        /// <summary>顿帧长度（按 60 FPS 折算的帧数）。</summary>
        public const int FreezeFrames = 10;

        private const double ReferenceFps = 60.0;
        private static bool _active;
        private static double _restoreTimeScale = 1.0;

        public static void Play()
        {
            if (_active)
            {
                return;
            }

            if (Engine.GetMainLoop() is not SceneTree tree)
            {
                return;
            }

            _active = true;
            _restoreTimeScale = Engine.TimeScale;
            Engine.TimeScale = 0.0;

            // ignoreTimeScale 让计时器按真实时间结束，不会因为 TimeScale = 0 而永远停住。
            tree.CreateTimer(
                FreezeFrames / ReferenceFps,
                processAlways: true,
                processInPhysics: false,
                ignoreTimeScale: true).Timeout += OnTimeout;
        }

        private static void OnTimeout()
        {
            Engine.TimeScale = _restoreTimeScale;
            _active = false;
        }
    }
}
