using Godot;

namespace CirnoSnowParty.Core
{
    /// <summary>确保 Music / SFX 总线存在（不依赖编辑器是否重新加载项目设置）。</summary>
    public static class AudioBusSetup
    {
        private static bool _done;

        public static void EnsureBuses()
        {
            if (_done)
            {
                return;
            }

            _done = true;

            Ensure("Music");
            Ensure("SFX");
        }

        private static void Ensure(string busName)
        {
            if (AudioServer.GetBusIndex(busName) >= 0)
            {
                return;
            }

            var index = AudioServer.BusCount;
            AudioServer.AddBus(index);
            AudioServer.SetBusName(index, busName);
            AudioServer.SetBusSend(index, "Master");
        }
    }
}
