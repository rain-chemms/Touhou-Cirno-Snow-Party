using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>雪特效染色：挂在特效预制件根节点下，Gold=true 时把模型与粒子染成浅金色。</summary>
    public partial class SnowEffectTint : Node
    {
        [Export] public bool Gold { get; set; }

        /// <summary>复制 pop 动画并移除颜色轨道，避免动画把金色刷回冰白。</summary>
        private void BuildGoldAnimation()
        {
            var player = GetParent().GetNodeOrNull<AnimationPlayer>("AnimationPlayer");
            var anim = player?.GetAnimation("pop");
            if (player == null || anim == null)
            {
                return;
            }

            var copy = (Animation)anim.Duplicate();
            var gold = new Color(1f, 0.82f, 0.28f);

            // 保留颜色轨道以维持透明渐变，但把颜色值改成金色（保留原有 alpha 序列）
            for (var i = 0; i < copy.GetTrackCount(); i++)
            {
                if (!copy.TrackGetPath(i).ToString().Contains("albedo_color"))
                {
                    continue;
                }

                var keys = copy.TrackGetKeyCount(i);
                for (var k = 0; k < keys; k++)
                {
                    if (copy.TrackGetKeyValue(i, k).As<Color>() is { } old)
                    {
                        copy.TrackSetKeyValue(i, k, new Color(gold.R, gold.G, gold.B, old.A));
                    }
                }
            }

            var library = new AnimationLibrary();
            library.AddAnimation("pop_gold", copy);
            player.AddAnimationLibrary("gold", library);
        }

        public override void _Ready()
        {
            if (!Gold)
            {
                return;
            }

            var gold = new Color(1f, 0.82f, 0.28f);   // 金黄（红分量必须为 1，否则会变绿）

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
                    copy.EmissionEnabled = false;                              // 不再靠自发光
                    copy.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded; // 无光照，颜色即最终色
                    copy.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
                    geometry.MaterialOverride = copy;
                }
            }

            BuildGoldAnimation();

            foreach (var node in GetParent().FindChildren("*", "GpuParticles3D", true, false))
            {
                if (node is GpuParticles3D particles && particles.ProcessMaterial is ParticleProcessMaterial process)
                {
                    var copy = (ParticleProcessMaterial)process.Duplicate();
                    copy.Color = gold;
                    particles.ProcessMaterial = copy;

                    // 粒子网格需要用顶点色作为 albedo，否则颜色不生效
                    if (particles.DrawPass1 is PrimitiveMesh mesh)
                    {
                        var material = mesh.Material as BaseMaterial3D ?? new StandardMaterial3D();
                        var copyMat = (BaseMaterial3D)material.Duplicate();
                        copyMat.VertexColorUseAsAlbedo = true;
                        copyMat.AlbedoColor = Colors.White;
                        copyMat.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
                        mesh.Material = copyMat;
                    }
                }
            }
        }
    }
}
