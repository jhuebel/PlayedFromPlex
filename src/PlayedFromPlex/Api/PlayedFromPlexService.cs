using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Services;
using PlayedFromPlex.PlexClient;
using PlayedFromPlex.Sync;

namespace PlayedFromPlex.Api
{
    public class PlayedFromPlexService : IService
    {
        private readonly SyncEngine _syncEngine;
        private readonly ILogger _logger;

        public PlayedFromPlexService(ILibraryManager libraryManager, IUserManager userManager,
            IUserDataManager userDataManager, ILogManager logManager)
        {
            _logger = logManager.GetLogger("PlayedFromPlex");
            _syncEngine = new SyncEngine(libraryManager, userManager, userDataManager, _logger);
        }

        public async Task<object> Post(TestConnectionRequest request)
        {
            try
            {
                var client = new PlexServerClient(request.ServerUrl, request.Token, _logger);
                var (machineIdentifier, version) = await client.TestConnectionAsync(CancellationToken.None).ConfigureAwait(false);

                return new TestConnectionResult
                {
                    Success = true,
                    ServerName = machineIdentifier,
                    Version = version
                };
            }
            catch (PlexClientException ex)
            {
                return new TestConnectionResult { Success = false, Error = ex.Message };
            }
        }

        public async Task<object> Get(GetPlexUsersRequest request)
        {
            var config = Plugin.Instance.PluginConfiguration;
            var serverUrl = string.IsNullOrEmpty(request.ServerUrl) ? config.PlexServerUrl : request.ServerUrl;
            var token = string.IsNullOrEmpty(request.Token) ? config.PlexToken : request.Token;

            var client = new PlexServerClient(serverUrl, token, _logger);

            var owner = await client.GetAccountInfoAsync(CancellationToken.None).ConfigureAwait(false);
            var homeUsers = await client.GetPlexHomeUsersAsync(CancellationToken.None).ConfigureAwait(false);

            var result = new List<PlexUserDto>
            {
                new PlexUserDto { Id = owner.Id, Username = owner.DisplayName, IsHomeUser = false, IsFriend = false }
            };

            foreach (var user in homeUsers)
            {
                if (result.Any(u => u.Id == user.Id))
                {
                    continue; // the owner also appears in the /home/users listing
                }

                result.Add(new PlexUserDto { Id = user.Id, Username = user.DisplayName, IsHomeUser = user.IsHomeUser, IsFriend = false });
            }

            try
            {
                var friends = await client.GetFriendsAsync(CancellationToken.None).ConfigureAwait(false);
                foreach (var user in friends)
                {
                    if (result.Any(u => u.Id == user.Id))
                    {
                        continue;
                    }

                    result.Add(new PlexUserDto { Id = user.Id, Username = user.DisplayName, IsHomeUser = false, IsFriend = true });
                }
            }
            catch (PlexClientException ex)
            {
                // Don't let a friends-list failure block showing Home users; just skip them.
                _logger.Warn("Could not load Plex friends list: {0}", ex.Message);
            }

            return result;
        }

        public async Task<object> Post(SyncNowRequest request)
        {
            var config = Plugin.Instance.PluginConfiguration;
            var result = await _syncEngine.RunSyncAsync(config, CancellationToken.None).ConfigureAwait(false);

            config.LastSuccessfulSyncUtc = DateTimeOffset.UtcNow;
            config.LastSyncSummary = result.Summarize();
            Plugin.Instance.SaveConfiguration();

            return new SyncResultDto
            {
                MoviesUpdated = result.MoviesUpdated,
                EpisodesUpdated = result.EpisodesUpdated,
                ItemsUnmatched = result.ItemsUnmatched,
                UsersProcessed = result.UsersProcessed,
                Warnings = result.Warnings,
                Summary = result.Summarize()
            };
        }

        public object Get(GetStatusRequest request)
        {
            var config = Plugin.Instance.PluginConfiguration;
            return new StatusDto
            {
                LastSuccessfulSyncUtc = config.LastSuccessfulSyncUtc,
                LastSyncSummary = config.LastSyncSummary
            };
        }
    }
}
