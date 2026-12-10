using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>给指定骨骼叠加一个程序化摆动（在动画之后写入，所以不会被 AnimationPlayer 覆盖）。</summary>
    public partial class BoneSway : Node
    {
        public Skeleton3D Skeleton { get; set; }
        public int BoneIndex { get; set; } = -1;
        public bool Active { get; set; }
        public float Amplitude { get; set; } = 1.4f;    // 度数
        public float Speed { get; set; } = 1.6f;

        private float _time;

        public override void _Process(double delta)
        {
            if (!Active || Skeleton == null || BoneIndex < 0)
            {
                return;
            }

            _time += (float)delta;

            var sway = new Vector3(
                Mathf.Sin(_time * Speed) * Amplitude,
                Mathf.Sin(_time * Speed * 0.62f + 1.1f) * Amplitude * 0.6f,
                Mathf.Sin(_time * Speed * 0.81f + 2.3f) * Amplitude * 0.8f);

            var offset = Quaternion.FromEuler(new Vector3(
                Mathf.DegToRad(sway.X),
                Mathf.DegToRad(sway.Y),
                Mathf.DegToRad(sway.Z)));

            var pose = Skeleton.GetBonePoseRotation(BoneIndex);
            Skeleton.SetBonePoseRotation(BoneIndex, (pose * offset).Normalized());
        }
    }
}
