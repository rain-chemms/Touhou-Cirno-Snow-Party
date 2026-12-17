using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 完美冻结施法姿势：在 AnimationPlayer 之后覆盖双臂骨骼，让双手平滑举过头顶。
    /// </summary>
    public partial class PerfectFreezeArmPose : Node
    {
        public Skeleton3D Skeleton { get; set; }
        public bool Active { get; set; }

        private const float RaiseTime = 0.18f;
        private const float LowerTime = 0.22f;
        private int _leftUpperArm = -1;
        private int _rightUpperArm = -1;
        private int _leftLowerArm = -1;
        private int _rightLowerArm = -1;
        private float _raise;

        public override void _Ready()
        {
            if (Skeleton == null || !IsInstanceValid(Skeleton))
            {
                return;
            }

            _leftUpperArm = Skeleton.FindBone("J_Bip_L_UpperArm");
            _rightUpperArm = Skeleton.FindBone("J_Bip_R_UpperArm");
            _leftLowerArm = Skeleton.FindBone("J_Bip_L_LowerArm");
            _rightLowerArm = Skeleton.FindBone("J_Bip_R_LowerArm");
        }

        public override void _Process(double delta)
        {
            if (Skeleton == null || !IsInstanceValid(Skeleton))
            {
                return;
            }

            if (!Active && _raise <= 0.0001f)
            {
                return;
            }

            var dt = (float)delta;
            var duration = Active ? RaiseTime : LowerTime;
            _raise = Mathf.MoveToward(_raise, Active ? 1f : 0f, dt / Mathf.Max(duration, 0.01f));
            var weight = Mathf.SmoothStep(0f, 1f, _raise);

            // 局部 Z 轴旋转把上臂抬到头顶，前臂伸直，使双手举高。
            ApplyBone(_leftUpperArm, new Vector3(0f, 0f, 1.6f), weight);
            ApplyBone(_rightUpperArm, new Vector3(0f, 0f, -1.6f), weight);
            ApplyBone(_leftLowerArm, Vector3.Zero, weight);
            ApplyBone(_rightLowerArm, Vector3.Zero, weight);
        }

        private void ApplyBone(int bone, Vector3 targetEuler, float weight)
        {
            if (bone < 0)
            {
                return;
            }

            var baseRotation = Skeleton.GetBonePoseRotation(bone);
            var targetRotation = Quaternion.FromEuler(targetEuler).Normalized();
            Skeleton.SetBonePoseRotation(bone, baseRotation.Slerp(targetRotation, weight).Normalized());
        }
    }
}
