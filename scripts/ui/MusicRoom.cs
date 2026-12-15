using Godot;

namespace CirnoSnowParty.UI
{
    /// <summary>音乐室：红魔馆门前留声机场景，右下角唱片抽屉可切歌，左下角返回主菜单。</summary>
    public partial class MusicRoom : Node3D
    {
        private AnimationPlayer _gateAnimation;
        private bool _closing;
        private bool _leaving;
        private RecordDrawer _recordDrawer;
        private Node3D _musicNoteFx;
        private readonly System.Collections.Generic.List<StandardMaterial3D> _noteFxMaterials = new();
        private float _noteFxAlpha;
        private bool _noteFxEmissionActive;
        private const float NoteFxFadeInTime = 0.35f;
        private const float NoteFxFadeOutTime = 0.5f;

        private sealed class HitMesh
        {
            public MeshInstance3D Instance;
            public Aabb Bounds;
            public Vector3[] Faces;
        }

        private readonly System.Collections.Generic.List<HitMesh> _gramophoneHitMeshes = new();

        public override void _Ready()
        {
            var back = GetNodeOrNull<BaseButton>("UI/BackButton");
            if (back != null)
            {
                back.Pressed += OnBackPressed;
            }

            _gateAnimation = GetNodeOrNull<AnimationPlayer>("Gate/AnimationPlayer");
            if (_gateAnimation != null && _gateAnimation.HasAnimation("GateOpen"))
            {
                _gateAnimation.Play("GateOpen");
            }

            HookRecordDrawer();
        }

        private void HookRecordDrawer()
        {
            var drawer = GetNodeOrNull<RecordDrawer>("UI/RecordDrawer");
            var camera = GetNodeOrNull<Camera3D>("Camera3D");
            var gramophone = GetNodeOrNull<Node3D>("Gramophone");
            if (drawer == null || camera == null || gramophone == null)
            {
                return;
            }

            _recordDrawer = drawer;
            _musicNoteFx = GetNodeOrNull<Node3D>("Gramophone/MusicNoteFx");
            SetupMusicNoteFxMaterials();

            drawer.SetGramophoneNode(gramophone);
            drawer.SetGramophoneAnimation(GetNodeOrNull<AnimationPlayer>("Gramophone/AnimationPlayer"));
            BuildGramophoneHitData(gramophone);
            drawer.GramophoneHoverTest = IsPointerOverGramophone;

            // 唱片旋转盘中心（Gramophone_Platter）的屏幕坐标，飞入/飞回都以盘面中心为准
            drawer.GramophoneScreenProvider = () =>
            {
                if (!camera.IsInsideTree())
                {
                    return null;
                }

                foreach (var hit in _gramophoneHitMeshes)
                {
                    if (!IsInstanceValid(hit.Instance) || hit.Instance.Name != "Gramophone_Platter")
                    {
                        continue;
                    }

                    var center = hit.Instance.GlobalTransform * hit.Bounds.GetCenter();
                    return camera.UnprojectPosition(center);
                }

                if (!gramophone.IsInsideTree())
                {
                    return null;
                }

                return camera.UnprojectPosition(gramophone.GlobalPosition + Vector3.Up * 1.0f);
            };
        }

        private void BuildGramophoneHitData(Node3D gramophone)
        {
            _gramophoneHitMeshes.Clear();
            CollectHitMeshes(gramophone);
        }

        private void CollectHitMeshes(Node node)
        {
            foreach (var child in node.GetChildren())
            {
                if (child is MeshInstance3D mesh && mesh.Mesh != null)
                {
                    var triangleMesh = mesh.Mesh.GenerateTriangleMesh();
                    var faces = triangleMesh?.GetFaces();
                    if (faces != null && faces.Length >= 3)
                    {
                        _gramophoneHitMeshes.Add(new HitMesh
                        {
                            Instance = mesh,
                            Bounds = mesh.Mesh.GetAabb(),
                            Faces = faces,
                        });
                    }
                }

                CollectHitMeshes(child);
            }
        }

        /// <summary>屏幕坐标是否命中留声机的任一 3D 网格（逐三角形求交）。</summary>
        private bool IsPointerOverGramophone(Vector2 screenPos)
        {
            var camera = GetNodeOrNull<Camera3D>("Camera3D");
            if (camera == null || !camera.IsInsideTree() || _gramophoneHitMeshes.Count == 0)
            {
                return false;
            }

            var origin = camera.ProjectRayOrigin(screenPos);
            var direction = camera.ProjectRayNormal(screenPos);

            foreach (var hit in _gramophoneHitMeshes)
            {
                var mesh = hit.Instance;
                if (!IsInstanceValid(mesh) || !mesh.IsInsideTree())
                {
                    continue;
                }

                var global = mesh.GlobalTransform;
                // 隐藏的唱片在 RecordRemove 末尾 scale=0，变换不可求逆，跳过
                if (Mathf.Abs(global.Basis.Determinant()) < 1e-8f)
                {
                    continue;
                }

                var inverse = global.AffineInverse();
                var localOrigin = inverse * origin;
                var localDirection = (inverse.Basis * direction).Normalized();

                if (!RayIntersectsAabb(localOrigin, localDirection, hit.Bounds))
                {
                    continue;
                }

                if (RayHitsFaces(localOrigin, localDirection, hit.Faces))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool RayIntersectsAabb(Vector3 origin, Vector3 direction, Aabb box)
        {
            var min = box.Position;
            var max = box.End;
            var tMin = 0f;
            var tMax = float.PositiveInfinity;

            for (var axis = 0; axis < 3; axis++)
            {
                var o = axis == 0 ? origin.X : axis == 1 ? origin.Y : origin.Z;
                var d = axis == 0 ? direction.X : axis == 1 ? direction.Y : direction.Z;
                var lo = axis == 0 ? min.X : axis == 1 ? min.Y : min.Z;
                var hi = axis == 0 ? max.X : axis == 1 ? max.Y : max.Z;

                if (Mathf.Abs(d) < 1e-8f)
                {
                    if (o < lo || o > hi)
                    {
                        return false;
                    }

                    continue;
                }

                var t1 = (lo - o) / d;
                var t2 = (hi - o) / d;
                if (t1 > t2)
                {
                    (t1, t2) = (t2, t1);
                }

                tMin = Mathf.Max(tMin, t1);
                tMax = Mathf.Min(tMax, t2);
                if (tMin > tMax)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool RayHitsFaces(Vector3 origin, Vector3 direction, Vector3[] faces)
        {
            for (var i = 0; i + 2 < faces.Length; i += 3)
            {
                var a = faces[i];
                var b = faces[i + 1];
                var c = faces[i + 2];
                var edge1 = b - a;
                var edge2 = c - a;
                var pvec = direction.Cross(edge2);
                var det = edge1.Dot(pvec);
                if (Mathf.Abs(det) < 1e-7f)
                {
                    continue;
                }

                var invDet = 1f / det;
                var tvec = origin - a;
                var u = tvec.Dot(pvec) * invDet;
                if (u < 0f || u > 1f)
                {
                    continue;
                }

                var qvec = tvec.Cross(edge1);
                var v = direction.Dot(qvec) * invDet;
                if (v < 0f || u + v > 1f)
                {
                    continue;
                }

                if (edge2.Dot(qvec) * invDet > 0.001f)
                {
                    return true;
                }
            }

            return false;
        }

        private void SetupMusicNoteFxMaterials()
        {
            _noteFxMaterials.Clear();
            if (_musicNoteFx == null)
            {
                return;
            }

            foreach (var child in _musicNoteFx.GetChildren())
            {
                if (child is not GpuParticles3D particles || particles.DrawPass1 == null)
                {
                    continue;
                }

                var material = particles.DrawPass1.SurfaceGetMaterial(0) as StandardMaterial3D;
                if (material == null)
                {
                    continue;
                }

                // 复制一份材质，避免影响其它实例；初始透明度为 0
                var copy = (StandardMaterial3D)material.Duplicate();
                particles.DrawPass1.SurfaceSetMaterial(0, copy);
                var color = copy.AlbedoColor;
                color.A = 0f;
                copy.AlbedoColor = color;
                _noteFxMaterials.Add(copy);
                particles.Emitting = false;
            }
        }

        public override void _Process(double delta)
        {
            if (_musicNoteFx == null || _noteFxMaterials.Count == 0)
            {
                return;
            }

            var playing = _recordDrawer != null && _recordDrawer.IsMusicPlaying;

            // 透明度渐变：开始播放时淡入，暂停/停止时淡出后再停止发射
            if (playing)
            {
                _noteFxAlpha = Mathf.MoveToward(_noteFxAlpha, 1f, (float)delta / NoteFxFadeInTime);
            }
            else
            {
                _noteFxAlpha = Mathf.MoveToward(_noteFxAlpha, 0f, (float)delta / NoteFxFadeOutTime);
            }

            if (playing && !_noteFxEmissionActive)
            {
                _noteFxEmissionActive = true;
                SetNoteFxEmitting(true);
            }
            else if (!playing && _noteFxEmissionActive && _noteFxAlpha <= 0.001f)
            {
                _noteFxEmissionActive = false;
                SetNoteFxEmitting(false);
            }

            foreach (var material in _noteFxMaterials)
            {
                if (!IsInstanceValid(material))
                {
                    continue;
                }

                var color = material.AlbedoColor;
                color.A = _noteFxAlpha;
                material.AlbedoColor = color;
            }
        }

        private void SetNoteFxEmitting(bool emitting)
        {
            if (_musicNoteFx == null)
            {
                return;
            }

            foreach (var child in _musicNoteFx.GetChildren())
            {
                if (child is GpuParticles3D particles)
                {
                    particles.Emitting = emitting;
                }
            }
        }

        private async void OnBackPressed()
        {
            if (_closing || _leaving)
            {
                return;
            }

            _closing = true;
            var back = GetNodeOrNull<BaseButton>("UI/BackButton");
            if (back != null)
            {
                back.Disabled = true;
            }

            // 离开时门先关上，再切回主菜单
            if (_gateAnimation != null && _gateAnimation.HasAnimation("GateClose"))
            {
                _gateAnimation.Play("GateClose");
                await ToSignal(_gateAnimation, "animation_finished");
            }

            if (!IsInsideTree())
            {
                return;
            }

            _leaving = true;
            var transition = CirnoSnowParty.Core.SceneTransition.Instance;
            if (transition != null)
            {
                transition.Play("res://scenes/ui/screens/mainMenu.tscn", cameraMove: false);
            }
            else
            {
                GetTree().ChangeSceneToFile("res://scenes/ui/screens/mainMenu.tscn");
            }
        }
    }
}
