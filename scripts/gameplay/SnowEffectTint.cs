using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 雪特效染色：挂在特效预制件根节点下。
    /// Gold=true 时染成浅金色；TintColor 的 alpha 大于 0 时使用指定颜色（完美冻结等彩色特效）。
    /// </summary>
    public partial class SnowEffectTint : Node
    {
        [Export] public bool Gold { get; set; }
        [Export] public Color TintColor { get; set; } = new Color(1f, 1f, 1f, 0f);

        /// <summary>SnowHitEffect 应播放的 pop 动画路径（带颜色库前缀）。</summary>
        public string ResolvedPopAnimation { get; private set; } = "pop";

        /// <summary>复制 pop 动画并改写颜色轨道，保留原有 alpha 渐变，避免动画把颜色刷回冰白。</summary>
        private void BuildTintedAnimation(Color color, string libraryName, string animationName)
        {
            var player = GetParent().GetNodeOrNull<AnimationPlayer>("AnimationPlayer");
            var anim = player?.GetAnimation("pop");
            if (player == null || anim == null)
            {
                return;
            }

            var copy = (Animation)anim.Duplicate();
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
                        copy.TrackSetKeyValue(i, k, new Color(color.R, color.G, color.B, old.A));
                    }
                }
            }

            var library = new AnimationLibrary();
            library.AddAnimation(animationName, copy);
            player.AddAnimationLibrary(libraryName, library);
            ResolvedPopAnimation = $"{libraryName}/{animationName}";
        }

        public override void _Ready()
        {
            var hasCustomColor = TintColor.A > 0.001f;
            if (!hasCustomColor && !Gold)
            {
                return;
            }

            var color = hasCustomColor ? TintColor : new Color(1f, 0.82f, 0.28f);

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
                    copy.AlbedoColor = color;
                    copy.EmissionEnabled = false;                              // 不再靠自发光
                    copy.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded; // 无光照，颜色即最终色
                    copy.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
                    geometry.MaterialOverride = copy;
                }
            }

            if (hasCustomColor)
            {
                BuildTintedAnimation(color, "tint", "pop_tint");
            }
            else
            {
                BuildTintedAnimation(color, "gold", "pop_gold");
            }

            foreach (var node in GetParent().FindChildren("*", "GpuParticles3D", true, false))
            {
                if (node is GpuParticles3D particles && particles.ProcessMaterial is ParticleProcessMaterial process)
                {
                    var copy = (ParticleProcessMaterial)process.Duplicate();
                    copy.Color = color;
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
