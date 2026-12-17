using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 完美冻结冲击波后的永江衣玖招牌姿势：
    /// 左手抬到帽檐/额前，右手收在腰侧，身体轻微侧转，作为冻结到恢复站立之间的后摇姿势。
    /// </summary>
    public partial class PerfectFreezeIkuPose : Node
    {
        public Skeleton3D Skeleton { get; set; }
        public bool Active { get; set; }

        private const float RaiseTime = 0.2f;
        private const float LowerTime = 0.24f;

        private readonly Godot.Collections.Array<int> _bones = new();
        private readonly Godot.Collections.Array<Quaternion> _targets = new();
        private float _weight;

        public override void _Ready()
        {
            if (Skeleton == null || !IsInstanceValid(Skeleton))
            {
                return;
            }

            AddTarget("J_Bip_L_UpperArm", new Vector3(0.15f, 0f, 1.3f));
            AddTarget("J_Bip_L_LowerArm", new Vector3(0f, 0f, 1.0f));
            AddTarget("J_Bip_R_LowerArm", new Vector3(0f, 0f, 0.65f));
            AddTarget("J_Bip_C_Spine", new Vector3(0f, -0.18f, 0f));
            AddTarget("J_Bip_C_Chest", new Vector3(0f, -0.18f, 0f));
            AddTarget("J_Bip_C_Head", new Vector3(0f, 0.25f, 0f));
        }

        private void AddTarget(string boneName, Vector3 euler)
        {
            var bone = Skeleton.FindBone(boneName);
            if (bone < 0)
            {
                return;
            }

            _bones.Add(bone);
            _targets.Add(Quaternion.FromEuler(euler).Normalized());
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
        }
    }
}
