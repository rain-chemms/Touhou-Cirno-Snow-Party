using Godot;

namespace CirnoSnowParty.Localization
{
    /// <summary>本地化入口：切换语言并持久化到 user://settings.cfg。</summary>
    public static class LocaleManager
    {
        public static readonly string[] Supported = { "en", "zh_CN", "zh_TW", "ja", "ko" };

        private const string ConfigPath = "user://settings.cfg";
        private const string Section = "locale";
        private const string Key = "language";

        public static string Current => TranslationServer.GetLocale();

        public static void Bootstrap()
        {
            var config = new ConfigFile();
            if (config.Load(ConfigPath) != Error.Ok)
            {
                return;
            }

            var saved = config.GetValue(Section, Key, "").AsString();
            if (!string.IsNullOrEmpty(saved))
            {
                Apply(saved);
            }
        }

        public static void Apply(string locale)
        {
            if (System.Array.IndexOf(Supported, locale) < 0)
            {
                return;
            }

            TranslationServer.SetLocale(locale);

            var config = new ConfigFile();
            config.Load(ConfigPath);
            config.SetValue(Section, Key, locale);
            config.Save(ConfigPath);
        }

        public static string Next()
        {
            var index = System.Array.IndexOf(Supported, Current);
            var next = Supported[(index + 1 + Supported.Length) % Supported.Length];
            Apply(next);
            return next;
        }
    }
}