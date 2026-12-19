using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 提供给 AI 闪避系统的弹道数据。所有进入 projectile 组的子弹都实现它，
    /// 让 Bot 按弹种、速度、加速度和威胁半径预测轨迹，而不是只识别少数几种雪球。
    /// </summary>
    public interface IBotDodgeThreat
    {
        PlayerController Shooter { get; }

        /// <summary>当前是否处于会伤害目标的阶段；例如完美冻结雪球被冻住时不应被当作飞行中的子弹。</summary>
        bool IsThreatActive { get; }

        /// <summary>翻滚无敌不能完全规避的伤害，例如雪导弹爆炸的范围伤害。</summary>
        bool RequiresMovementToAvoid { get; }

        Vector3 ThreatPosition { get; }

        Vector3 ThreatVelocity { get; }

        Vector3 ThreatAcceleration { get; }

        float ThreatRadius { get; }

        /// <summary>从当前位置起，Bot 需要预测多少秒内的弹道。</summary>
        float ThreatHorizon { get; }
    }
}
