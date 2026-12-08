using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>分体受击盒：挂在角色身上，记录部位名与伤害倍率。</summary>
    public partial class Hitbox : Area3D
    {
        [Export] public string PartName { get; set; } = "body";
        [Export] public float DamageMultiplier { get; set; } = 1f;

        public Node3D Owner3D { get; set; }

        public override void _Ready()
        {
            AddToGroup("hitbox");
            Monitoring = true;
            Monitorable = true;
        }
    }
}
