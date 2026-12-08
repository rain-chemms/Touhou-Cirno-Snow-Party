using Godot;
using CirnoSnowParty.Core;

namespace CirnoSnowParty.Gameplay
{
    /// <summary>训练室：生成角色与训练人偶，ESC 返回角色选择。</summary>
    public partial class TrainingRoom : Node3D
    {
        private Label _loadoutLabel;

        public override void _Ready()
        {
            BuildMeshColliders();
            _loadoutLabel = GetNodeOrNull<Label>("%LoadoutLabel");
            if (_loadoutLabel != null && GameState.Instance != null)
            {
                _loadoutLabel.Text =
                    $"R: {GameState.Instance.RangedWeapon}   M: {GameState.Instance.MeleeWeapon}   Spell: {string.Join(", ", GameState.Instance.Spells)}";
            }
        }

        /// <summary>用装饰物自身网格生成 MeshCollider（三角网碰撞），替换掉粗略的圆柱/球体。</summary>
        private void BuildMeshColliders()
        {
            foreach (var child in GetChildren())
            {
                // 移除旧的粗略碰撞
                var old = child.GetNodeOrNull<Node3D>("PropCol");
                if (old != null)
                {
                    old.QueueFree();
                }

                if (!child.Name.ToString().StartsWith("Prop"))
                {
                    continue;
                }

                var body = new StaticBody3D { Name = "MeshBody" };
                child.AddChild(body);

                foreach (var node in child.FindChildren("*", "MeshInstance3D", true, false))
                {
                    if (node is not MeshInstance3D meshInstance || meshInstance.Mesh == null)
                    {
                        continue;
                    }

                    var shape = meshInstance.Mesh.CreateTrimeshShape();
                    if (shape == null)
                    {
                        continue;
                    }

                    var collision = new CollisionShape3D { Shape = shape };
                    body.AddChild(collision);
                }
            }
        }

        private void SpawnCharacter()
        {
            var scene = GD.Load<PackedScene>("res://scenes/characters/cirno.tscn");
            if (scene == null)
            {
                return;
            }

            var cirno = scene.Instantiate<Node3D>();
            cirno.Name = "Cirno";
            cirno.Position = new Vector3(0f, 0f, 4f);
            cirno.RotationDegrees = new Vector3(0f, 180f, 0f);
            AddChild(cirno);
        }

        public override void _UnhandledInput(InputEvent @event)
        {
            if (@event.IsActionPressed("ui_cancel"))
            {
                OnExit();
                GetViewport().SetInputAsHandled();
            }
        }

        public void OnExit()
        {
            GameState.GoTo("res://scenes/ui/screens/characterSelect.tscn");
        }
    }
}
