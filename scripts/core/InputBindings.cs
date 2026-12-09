using Godot;
using System.Collections.Generic;

namespace CirnoSnowParty.Core
{
    /// <summary>键位映射：默认键位、运行时重绑定与持久化（user://keys.cfg）。</summary>
    public static class InputBindings
    {
        public static readonly (string action, Key key, string label)[] Defaults =
        {
            ("moveUp", Key.W, "前进"),
            ("moveDown", Key.S, "后退"),
            ("moveLeft", Key.A, "左移"),
            ("moveRight", Key.D, "右移"),
            ("jump", Key.Space, "跳跃 / 悬浮"),
            ("roll", Key.Shift, "翻滚"),
            ("sneak", Key.Alt, "潜行"),
            ("skill1", Key.Q, "必杀技 1"),
            ("skill2", Key.E, "必杀技 2"),
            ("spell", Key.F, "符卡"),
            ("item", Key.R, "道具"),
            ("switchSpell", Key.Ctrl, "切换符卡"),
        };

        private const string ConfigPath = "user://keys.cfg";
        private const string Section = "keys";

        private static bool _initialised;

        public static void EnsureDefaults()
        {
            if (_initialised)
            {
                return;
            }

            _initialised = true;
            foreach (var (action, key, _) in Defaults)
            {
                if (!InputMap.HasAction(action))
                {
                    InputMap.AddAction(action);
                }

                InputMap.ActionEraseEvents(action);
                InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
            }

            var config = new ConfigFile();
            if (config.Load(ConfigPath) != Error.Ok)
            {
                return;
            }

            foreach (var (action, _, _) in Defaults)
            {
                var saved = config.GetValue(Section, action, -1).AsInt32();
                if (saved > 0)
                {
                    SetBinding(action, (Key)saved);
                }
            }
        }

        public static void SetBinding(string action, Key key)
        {
            if (!InputMap.HasAction(action))
            {
                InputMap.AddAction(action);
            }

            InputMap.ActionEraseEvents(action);
            InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });

            var config = new ConfigFile();
            config.Load(ConfigPath);
            config.SetValue(Section, action, (int)key);
            config.Save(ConfigPath);
        }

        public static Key GetBinding(string action)
        {
            EnsureDefaults();   // 主菜单打开设置时也要能拿到已保存的键位
            foreach (var evt in InputMap.ActionGetEvents(action))
            {
                if (evt is InputEventKey keyEvent)
                {
                    return keyEvent.PhysicalKeycode;
                }
            }

            return Key.None;
        }

        /// <summary>把所有动作恢复为默认键位并保存。</summary>
        public static void ResetDefaults()
        {
            foreach (var (action, key, _) in Defaults)
            {
                SetBinding(action, key);
            }
        }

        public static string KeyName(Key key) => OS.GetKeycodeString(key);
    }
}
