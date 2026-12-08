using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>雪特效染色：挂在特效预制件根节点下，Gold=true 时把模型与粒子染成浅金色。</summary>
    public partial class SnowEffectTint : Node
    {
        [Export] public bool Gold { get; set; }

        public override void _Ready()
        {
            if (!Gold)
            {
                return;
            }

            var gold = new Color(1f, 0.86f, 0.5f);

            foreach (var node in GetParent().FindChildren("*", "GeometryInstance3D", true, false))
            {
                if (node is GeometryInstance3D geometry)
                {
                    var material = geometry.MaterialOverride as BaseMaterial3D ?? (geometry is MeshInstance3D m && m.Mesh != null && m.Mesh.GetSurfaceCount() > 0 ? m.GetActiveMaterial(0) as BaseMaterial3D : null);
                    if (material == null)
                    {
                        continue;
                    }

                    var copy = (BaseMaterial3D)material.Duplicate();
                    copy.AlbedoColor = gold;
                    copy.EmissionEnabled = true;
                    copy.Emission = gold;
                    copy.EmissionEnergyMultiplier = 3.5f;
                    copy.ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel;
                    geometry.MaterialOverride = copy;
                }
            }

            foreach (var node in GetParent().FindChildren("*", "GpuParticles3D", true, false))
            {
                if (node is GpuParticles3D particles && particles.ProcessMaterial is ParticleProcessMaterial process)
                {
                    var copy = (ParticleProcessMaterial)process.Duplicate();
                    copy.Color = gold;
                    particles.ProcessMaterial = copy;
                }
            }
        }
    }
}
