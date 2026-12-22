using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 寒冰破片主弹的飞行表现：出生时用平滑淡入的滚转、轻微俯仰摆动和缩放过渡进入飞行姿态。
    /// 只挂在视觉枢轴上，不改变主弹根节点的速度对齐、判定或轨迹。
    /// </summary>
    public partial class IcePickShardFlightAnimation : Node3D
    {
        [Export] public float BlendInTime { get; set; } = 0.2f;
        [Export] public float SpinDegreesPerSecond { get; set; } = 300f;
        [Export] public float WobbleDegrees { get; set; } = 4.5f;
        [Export] public float WobbleFrequency { get; set; } = 5.5f;
        [Export] public float SpawnScale { get; set; } = 0.72f;

        private Vector3 _restRotation;
        private Vector3 _restScale;
        private float _age;
        private float _spinAngle;

        public override void _Ready()
        {
            _restRotation = Rotation;
            _restScale = Scale;
            Scale = _restScale * SpawnScale;
        }

        public override void _Process(double delta)
        {
            var dt = (float)delta;
            _age += dt;

            var blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp(_age / Mathf.Max(BlendInTime, 0.01f), 0f, 1f));
            _spinAngle += Mathf.DegToRad(SpinDegreesPerSecond) * blend * dt;

            var wobble = Mathf.DegToRad(WobbleDegrees) * blend;
            var phase = _age * WobbleFrequency;
            var wobbleX = Mathf.Sin(phase) * wobble;
            var wobbleY = Mathf.Cos(phase * 0.71f + 0.6f) * wobble * 0.7f;

            Rotation = _restRotation + new Vector3(wobbleX, wobbleY, _spinAngle);
            Scale = _restScale * Mathf.Lerp(SpawnScale, 1f, blend);
        }
    }
}
