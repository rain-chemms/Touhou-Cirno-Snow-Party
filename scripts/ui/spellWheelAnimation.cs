using Godot;

namespace CirnoSnowParty.UI
{
    /// <summary>
    /// 符卡轮盘旋转动画：战斗 HUD 与符卡配置界面共用同一套步进角度、缓动和时长。
    /// 6 个分支每格 60°；连续快速按键时目标角度绝对累计，避免停在半格。
    /// </summary>
    public static class SpellWheelAnimation
    {
        public const float SlotDegrees = 60f;
        public const float MinTurnTime = 0.22f;
        public const float MaxTurnTime = 0.45f;

        public static float SnapAngle(float degrees)
        {
            return Mathf.Round(degrees / SlotDegrees) * SlotDegrees;
        }

        public static float TurnDuration(float remainingDegrees)
        {
            return Mathf.Clamp(
                MinTurnTime + (remainingDegrees / SlotDegrees - 1f) * 0.06f,
                MinTurnTime,
                MaxTurnTime);
        }

        public static Tween Play(CanvasItem target, Tween previous, float targetDegrees, float duration)
        {
            previous?.Kill();
            var tween = target.CreateTween();
            tween.SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            tween.TweenProperty(target, "rotation_degrees", targetDegrees, duration);
            return tween;
        }
    }
}
