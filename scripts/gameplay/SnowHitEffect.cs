using Godot;
using System.Collections.Generic;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>命中特效：AnimationPlayer 驱动 pop（缩放）与 fade（透明度）动画。</summary>
    public partial class SnowHitEffect : Node3D
    {
        [Export] public float Lifetime { get; set; } = 0.45f;

        /// <summary>由动画器写入：0=不透明，1=完全透明。</summary>
        [Export]
        public float Fade
        {
            get => _fade;
            set
            {
                _fade = value;
                ApplyFade();
            }
        }

        private float _fade;
        private readonly List<GeometryInstance3D> _meshes = new();
        private float _age;

        public override void _Ready()
        {
            foreach (var node in FindChildren("*", "GeometryInstance3D", true, false))
            {
                if (node is GeometryInstance3D geometry)
                {
                    _meshes.Add(geometry);
                    EnableAlpha(geometry);
                }
            }

            if (GetNodeOrNull<AnimationPlayer>("AnimationPlayer") is { } player)
            {
                var resolved = GetNodeOrNull<SnowEffectTint>("Tint")?.ResolvedPopAnimation;
                player.Play(!string.IsNullOrEmpty(resolved) && player.HasAnimation(resolved) ? resolved : "pop");
            }

            foreach (var node in FindChildren("*", "GpuParticles3D", true, false))
            {
                if (node is GpuParticles3D particles)
                {
                    particles.Restart();
                    particles.Emitting = true;
                }
            }
        }

        /// <summary>把网格材质改成 Alpha 混合，否则 transparency 属性不会生效。</summary>
        private static void EnableAlpha(GeometryInstance3D geometry)
        {
            if (geometry is not MeshInstance3D mesh || mesh.Mesh == null)
            {
                return;
            }

            for (var i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                var material = mesh.GetActiveMaterial(i);
                if (material is BaseMaterial3D baseMaterial)
                {
                    var copy = (BaseMaterial3D)baseMaterial.Duplicate();
                    copy.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
                    mesh.SetSurfaceOverrideMaterial(i, copy);
                }
            }
        }

        private void ApplyFade()
        {
            foreach (var mesh in _meshes)
            {
                if (mesh != null)
                {
                    mesh.Transparency = _fade;
                }
            }
        }

        public override void _Process(double delta)
        {
            _age += (float)delta;
            if (_age >= Lifetime)
            {
                QueueFree();
            }
        }
    }
}
