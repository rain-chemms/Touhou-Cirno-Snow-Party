using System.Collections.Generic;
using Godot;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>
    /// 骑士踢主拖尾：沿脚部真实移动路径生成世界空间丝带，而不是竖向粒子柱。
    /// 顶点颜色负责按存活时间淡出，丝带本身始终围绕路径弯曲并朝向相机。
    /// </summary>
    public partial class KnightKickTrailRibbon : MeshInstance3D
    {
        [Export] public float Lifetime { get; set; } = 0.36f;
        [Export] public float HeadWidth { get; set; } = 0.62f;
        [Export] public float TailWidth { get; set; } = 0.025f;
        [Export] public float MinSampleDistance { get; set; } = 0.035f;
        [Export] public float MaxSampleDistance { get; set; } = 6f;
        [Export] public int MaxSamples { get; set; } = 40;
        [Export] public float AlphaPower { get; set; } = 1.35f;
        [Export] public float WidthPower { get; set; } = 0.72f;

        private const string RibbonMaterialPath = "res://gameAsset/materials/vfx/knightKickTrailRibbon.tres";

        private struct Sample
        {
            public Vector3 Position;
            public float Time;
        }

        private readonly List<Sample> _samples = new();
        private ImmediateMesh? _mesh;
        private ShaderMaterial? _material;
        private float _time;
        private bool _emitting;
        private bool _hasPreviousSide;
        private Vector3 _previousSide;

        public override void _Ready()
        {
            TopLevel = true;
            GlobalTransform = Transform3D.Identity;
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            ExtraCullMargin = 6f;
            ProcessPhysicsPriority = 100;

            _mesh = new ImmediateMesh();
            Mesh = _mesh;
            _material = GD.Load<ShaderMaterial>(RibbonMaterialPath);
            if (_material != null)
            {
                MaterialOverride = _material;
            }

            Visible = false;
            SetPhysicsProcess(false);
        }

        public override void _PhysicsProcess(double delta)
        {
            _time += (float)delta;

            if (_emitting)
            {
                var anchor = GetParent<Node3D>();
                if (anchor != null && IsInstanceValid(anchor))
                {
                    AddSample(anchor.GlobalPosition);
                }
            }

            while (_samples.Count > 0 && _time - _samples[0].Time > Lifetime)
            {
                _samples.RemoveAt(0);
            }

            while (_samples.Count > MaxSamples)
            {
                _samples.RemoveAt(0);
            }

            RebuildRibbon();

            if (!_emitting && _samples.Count == 0)
            {
                SetPhysicsProcess(false);
            }
        }

        public void BeginTrail()
        {
            _samples.Clear();
            _hasPreviousSide = false;
            _previousSide = Vector3.Zero;
            _emitting = true;
            SetPhysicsProcess(true);
        }

        public void StopTrail()
        {
            _emitting = false;
        }

        private void AddSample(Vector3 position)
        {
            if (_samples.Count == 0)
            {
                _samples.Add(new Sample { Position = position, Time = _time });
                return;
            }

            var last = _samples[^1].Position;
            var distance = position.DistanceTo(last);
            if (distance > MaxSampleDistance)
            {
                // 角色被重置/传送时不要把整张地图连成一条丝带。
                _samples.Clear();
                _samples.Add(new Sample { Position = position, Time = _time });
                return;
            }

            if (distance < MinSampleDistance)
            {
                return;
            }

            _samples.Add(new Sample { Position = position, Time = _time });
        }

        private void RebuildRibbon()
        {
            if (_mesh == null)
            {
                return;
            }

            _mesh.ClearSurfaces();
            if (_material == null || _samples.Count < 2)
            {
                Visible = _samples.Count >= 2;
                return;
            }

            var camera = GetViewport().GetCamera3D();
            var cameraPosition = camera != null
                ? camera.GlobalPosition
                : GlobalPosition + new Vector3(0f, 3f, 4f);

            _mesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip, _material);
            _hasPreviousSide = false;

            // 从最新点（头部）向最旧点（尾部）铺开，UV.y 与年龄同步。
            for (var i = _samples.Count - 1; i >= 0; i--)
            {
                var sample = _samples[i];
                var ageRatio = Mathf.Clamp((_time - sample.Time) / Mathf.Max(Lifetime, 0.01f), 0f, 1f);
                var tangent = GetTangent(i);
                var toCamera = cameraPosition - sample.Position;
                if (toCamera.LengthSquared() < 0.0001f)
                {
                    toCamera = Vector3.Forward;
                }

                var side = tangent.Cross(toCamera);
                if (side.LengthSquared() < 0.0001f)
                {
                    side = tangent.Cross(Vector3.Up);
                }

                if (side.LengthSquared() < 0.0001f)
                {
                    side = Vector3.Right;
                }

                side = side.Normalized();
                if (_hasPreviousSide && side.Dot(_previousSide) < 0f)
                {
                    side = -side;
                }

                _previousSide = side;
                _hasPreviousSide = true;

                var width = TailWidth + (HeadWidth - TailWidth) * Mathf.Pow(1f - ageRatio, WidthPower);
                var halfWidth = width * 0.5f;
                var alpha = Mathf.Pow(1f - ageRatio, AlphaPower);
                var color = new Color(1f, 1f, 1f, alpha);

                _mesh.SurfaceSetColor(color);
                _mesh.SurfaceSetUV(new Vector2(0f, ageRatio));
                _mesh.SurfaceAddVertex(sample.Position - side * halfWidth);

                _mesh.SurfaceSetColor(color);
                _mesh.SurfaceSetUV(new Vector2(1f, ageRatio));
                _mesh.SurfaceAddVertex(sample.Position + side * halfWidth);
            }

            _mesh.SurfaceEnd();
            Visible = true;
        }

        private Vector3 GetTangent(int index)
        {
            var count = _samples.Count;
            if (count < 2)
            {
                return Vector3.Forward;
            }

            var previous = _samples[Mathf.Max(index - 1, 0)].Position;
            var next = _samples[Mathf.Min(index + 1, count - 1)].Position;
            var tangent = next - previous;
            if (tangent.LengthSquared() > 0.000001f)
            {
                return tangent.Normalized();
            }

            if (index > 0)
            {
                tangent = _samples[index].Position - _samples[index - 1].Position;
            }
            else
            {
                tangent = _samples[index + 1].Position - _samples[index].Position;
            }

            return tangent.LengthSquared() > 0.000001f ? tangent.Normalized() : Vector3.Forward;
        }
    }
}
