using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Tasks;
using PlayedFromPlex.Sync;

namespace PlayedFromPlex.ScheduledTasks
{
    public class PlexPlaystateSyncTask : IScheduledTask
    {
        private readonly SyncEngine _syncEngine;

        public PlexPlaystateSyncTask(ILibraryManager libraryManager, IUserManager userManager,
            IUserDataManager userDataManager, ILogManager logManager)
        {
            _syncEngine = new SyncEngine(libraryManager, userManager, userDataManager, logManager.GetLogger("PlayedFromPlex"));
        }

        public string Key => "PlayedFromPlexSyncTask";

        public string Name => "Sync played status from Plex";

        public string Description =>
            "Imports played/unplayed status, play counts, and resume positions from Plex for mapped users.";

        public string Category => "Played From Plex";

        public async Task Execute(CancellationToken cancellationToken, IProgress<double> progress)
        {
            var config = Plugin.Instance.PluginConfiguration;
            var result = await _syncEngine.RunSyncAsync(config, cancellationToken, progress).ConfigureAwait(false);

            config.LastSuccessfulSyncUtc = DateTimeOffset.UtcNow;
            config.LastSyncSummary = result.Summarize();
            Plugin.Instance.SaveConfiguration();
        }

        public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => new[]
        {
            new TaskTriggerInfo
            {
                Type = TaskTriggerInfo.TriggerInterval,
                IntervalTicks = TimeSpan.FromHours(6).Ticks
            }
        };
    }
}
