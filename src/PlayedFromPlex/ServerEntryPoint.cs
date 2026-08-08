using MediaBrowser.Controller.Plugins;

namespace PlayedFromPlex
{
    // One-way pull sync: nothing here needs to subscribe to playback/library events.
    // IScheduledTask and IService implementations in this assembly are auto-discovered
    // by Emby's host, so this entry point has no wiring to do.
    public class ServerEntryPoint : IServerEntryPoint
    {
        public void Run()
        {
        }

        public void Dispose()
        {
        }
    }
}
