using System.Collections.Generic;
using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 骑士踢下踢阶段的专用姿势：右腿向目标方向伸踢、左腿收膝、身体略微前压。
    /// 挂在 AnimationPlayer 下运行，在动画写入骨骼后覆盖对应骨骼，避免和基础动画互相打架。
    /// 同时按当前踢向驱动整个视觉根做俯仰倾斜；碰撞、血条和判定不随视觉旋转。
    /// </summary>
    public partial class KnightKickDivePose : Node
    {
        public Skeleton3D Skeleton { get; set; }
        public Node3D? Visual { get; set; }
        public Quaternion VisualRestQuaternion { get; set; } = Quaternion.Identity;
        public bool Active { get; set; }
        /// <summary>按当前下踢方向计算的身体前倾角；负值表示后仰。</summary>
        public float TiltXDegrees { get; set; }

        private const float RaiseTime = 0.05f;
        private const float LowerTime = 0.12f;

        private readonly List<int> _bones = new();
        private readonly List<Quaternion> _targets = new();
        private float _weight;

        public override void _Ready()
        {
            if (Skeleton == null || !IsInstanceValid(Skeleton))
            {
                return;
            }

            // 以骨骼 rest 姿态为基准叠加局部位移，确保不同骨骼的原始朝向不会互相干扰。
            // 右腿向斜下前方伸踢，左腿向后屈膝收起；上身前压，形成飞踢轮廓。
            AddTarget("J_Bip_R_UpperLeg", new Vector3(50f, 0f, 0f));
            AddTarget("J_Bip_R_LowerLeg", new Vector3(0f, 0f, 0f));
            AddTarget("J_Bip_R_Foot", new Vector3(30f, 0f, 0f));
            AddTarget("J_Bip_L_UpperLeg", new Vector3(-15f, 0f, 0f));
            AddTarget("J_Bip_L_LowerLeg", new Vector3(-85f, 0f, 0f));
            AddTarget("J_Bip_L_Foot", new Vector3(20f, 0f, 0f));

            // 空中下踢时身体前压、抬头，让踢击方向更有冲击感。
            AddTarget("J_Bip_C_Spine", new Vector3(12f, 0f, 0f));
            AddTarget("J_Bip_C_Chest", new Vector3(8f, 0f, 0f));
            AddTarget("J_Bip_C_Head", new Vector3(-10f, 0f, 0f));
        }

        private void AddTarget(string boneName, Vector3 offsetDegrees)
        {
            var bone = Skeleton.FindBone(boneName);
            if (bone < 0)
            {
                return;
            }

            var restRotation = Skeleton.GetBoneRest(bone).Basis.Orthonormalized().GetRotationQuaternion();
            var offset = Quaternion.FromEuler(new Vector3(
                Mathf.DegToRad(offsetDegrees.X),
                Mathf.DegToRad(offsetDegrees.Y),
                Mathf.DegToRad(offsetDegrees.Z)));
            _bones.Add(bone);
            _targets.Add((restRotation * offset).Normalized());
        }

        public override void _Process(double delta)
        {
            if (Skeleton == null || !IsInstanceValid(Skeleton))
            {
                return;
            }

            if (!Active && _weight <= 0.0001f)
            {
                return;
            }

            var dt = (float)delta;
            var duration = Active ? RaiseTime : LowerTime;
            _weight = Mathf.MoveToward(_weight, Active ? 1f : 0f, dt / Mathf.Max(duration, 0.01f));
            var weight = Mathf.SmoothStep(0f, 1f, _weight);

            for (var i = 0; i < _bones.Count; i++)
            {
                var bone = _bones[i];
                var baseRotation = Skeleton.GetBonePoseRotation(bone);
                Skeleton.SetBonePoseRotation(bone, baseRotation.Slerp(_targets[i], weight).Normalized());
            }

            // 整个人物视觉根随当前踢向做俯仰倾斜；碰撞体、血条和技能判定不跟随旋转。
            // 绕角色本地 X 轴正向旋转会把 +Y（头顶）压向 +Z（正面），即朝踢击方向前倾。
            if (Visual != null && IsInstanceValid(Visual))
            {
                var tilt = Quaternion.FromEuler(new Vector3(
                    Mathf.DegToRad(TiltXDegrees) * weight,
                    0f,
                    0f));
                Visual.Quaternion = (VisualRestQuaternion * tilt).Normalized();
            }
        }
    }
}
