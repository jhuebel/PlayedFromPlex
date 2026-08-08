using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Logging;
using PlayedFromPlex.Configuration;
using PlayedFromPlex.PlexClient;
using PlayedFromPlex.PlexClient.Models;

namespace PlayedFromPlex.Sync
{
    public class SyncEngine
    {
        private readonly ILibraryManager _libraryManager;
        private readonly IUserManager _userManager;
        private readonly IUserDataManager _userDataManager;
        private readonly ILogger _logger;

        public SyncEngine(ILibraryManager libraryManager, IUserManager userManager, IUserDataManager userDataManager, ILogger logger)
        {
            _libraryManager = libraryManager;
            _userManager = userManager;
            _userDataManager = userDataManager;
            _logger = logger;
        }

        public async Task<SyncResult> RunSyncAsync(PluginConfiguration config, CancellationToken cancellationToken, IProgress<double> progress = null)
        {
            var result = new SyncResult();

            if (string.IsNullOrWhiteSpace(config.PlexServerUrl) || string.IsNullOrWhiteSpace(config.PlexToken))
            {
                result.Warnings.Add("Plex server URL or token is not configured.");
                return result;
            }

            var mappings = (config.UserMappings ?? Array.Empty<PlexUserMapping>()).ToList();
            if (mappings.Count == 0)
            {
                result.Warnings.Add("No Plex-to-Emby user mappings are configured.");
                return result;
            }

            var options = new SyncOptions
            {
                SyncResumePosition = config.SyncResumePosition,
                SyncPlayCount = config.SyncPlayCount,
                OverwriteUnwatchedOnEmby = config.OverwriteUnwatchedOnEmby,
                UseTitleYearFallbackMatch = config.UseTitleYearFallbackMatch
            };

            var plexClient = new PlexServerClient(config.PlexServerUrl, config.PlexToken, _logger);

            string machineIdentifier;
            IReadOnlyList<PlexLibrarySection> sections;
            try
            {
                (machineIdentifier, _) = await plexClient.TestConnectionAsync(cancellationToken).ConfigureAwait(false);
                sections = await plexClient.GetLibrarySectionsAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (PlexClientException ex)
            {
                _logger.ErrorException("Failed to connect to Plex", ex);
                result.Warnings.Add($"Could not connect to Plex: {ex.Message}");
                return result;
            }

            var movieSectionKeys = sections
                .Where(s => string.Equals(s.Type, "movie", StringComparison.OrdinalIgnoreCase))
                .Select(s => s.Key)
                .ToList();
            var showSectionKeys = sections
                .Where(s => string.Equals(s.Type, "show", StringComparison.OrdinalIgnoreCase))
                .Select(s => s.Key)
                .ToList();

            var movies = _libraryManager
                .GetItemList(new InternalItemsQuery { IncludeItemTypes = new[] { "Movie" }, Recursive = true })
                .OfType<Movie>()
                .ToList();
            var seriesList = _libraryManager
                .GetItemList(new InternalItemsQuery { IncludeItemTypes = new[] { "Series" }, Recursive = true })
                .OfType<Series>()
                .ToList();
            var episodes = _libraryManager
                .GetItemList(new InternalItemsQuery { IncludeItemTypes = new[] { "Episode" }, Recursive = true })
                .OfType<Episode>()
                .ToList();

            var episodesBySeriesId = episodes.GroupBy(e => e.SeriesId).ToDictionary(g => g.Key, g => g.ToList());
            var matcher = new ProviderIdMatcher(movies, seriesList);

            var percentPerUser = 100.0 / mappings.Count;
            double currentProgress = 0;

            foreach (var mapping in mappings)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    await SyncForUserAsync(
                            plexClient, config, mapping, machineIdentifier, movieSectionKeys, showSectionKeys,
                            matcher, episodesBySeriesId, options, result, cancellationToken)
                        .ConfigureAwait(false);
                    result.UsersProcessed++;
                }
                catch (PlexClientException ex)
                {
                    _logger.ErrorException("Error syncing Plex data for mapping {0}", ex, mapping.PlexUsername);
                    result.Warnings.Add($"Failed to sync for Plex user '{mapping.PlexUsername}': {ex.Message}");
                }

                currentProgress += percentPerUser;
                progress?.Report(currentProgress);
            }

            return result;
        }

        private async Task SyncForUserAsync(
            PlexServerClient plexClient,
            PluginConfiguration config,
            PlexUserMapping mapping,
            string machineIdentifier,
            List<string> movieSectionKeys,
            List<string> showSectionKeys,
            ProviderIdMatcher matcher,
            Dictionary<long, List<Episode>> episodesBySeriesId,
            SyncOptions options,
            SyncResult result,
            CancellationToken cancellationToken)
        {
            if (!Guid.TryParse(mapping.EmbyUserId, out var embyUserGuid))
            {
                result.Warnings.Add($"Mapping for Plex user '{mapping.PlexUsername}' has an invalid Emby user id.");
                return;
            }

            var embyUser = _userManager.GetUserById(embyUserGuid);
            if (embyUser == null)
            {
                result.Warnings.Add($"Emby user for mapping '{mapping.PlexUsername}' no longer exists.");
                return;
            }

            var effectiveToken = config.PlexToken;
            if (mapping.IsHomeUser)
            {
                // The switched token is a plex.tv *account* token; it isn't accepted by the
                // Plex Media Server's own API. Exchange it for a server-scoped access token
                // (see GetServerAccessTokenAsync for why) before using it against /library/....
                var accountToken = await plexClient
                    .SwitchToHomeUserTokenAsync(config.PlexToken, mapping.PlexUserId, cancellationToken)
                    .ConfigureAwait(false);
                effectiveToken = await plexClient
                    .GetServerAccessTokenAsync(accountToken, machineIdentifier, cancellationToken)
                    .ConfigureAwait(false);
            }
            else if (mapping.IsFriend)
            {
                // A friend's shared_servers grant already carries a server-scoped access token -
                // no switch/exchange step needed (see GetFriendAccessTokenAsync for why).
                effectiveToken = await plexClient
                    .GetFriendAccessTokenAsync(mapping.PlexUserId, machineIdentifier, cancellationToken)
                    .ConfigureAwait(false);
            }
            else
            {
                _logger.Warn(
                    "Mapping for Plex user '{0}' is neither a Home/managed user nor a friend; watched data will mirror the server owner account.",
                    mapping.PlexUsername);
            }

            foreach (var sectionKey in movieSectionKeys)
            {
                cancellationToken.ThrowIfCancellationRequested();

                IReadOnlyList<PlexMetadata> plexMovies;
                try
                {
                    plexMovies = await plexClient.GetAllMoviesAsync(sectionKey, effectiveToken, cancellationToken).ConfigureAwait(false);
                }
                catch (PlexClientException ex)
                {
                    // Plex's per-library sharing means a mapped user may not have access to every
                    // section the owner sees (e.g. a personal library excluded from a Home profile).
                    // Skip just this section rather than aborting the whole user's sync.
                    _logger.Warn(
                        "Skipping movie section {0} for Plex user '{1}': {2}", sectionKey, mapping.PlexUsername, ex.Message);
                    result.Warnings.Add($"Plex user '{mapping.PlexUsername}' has no access to movie section {sectionKey}, skipped.");
                    continue;
                }

                foreach (var plexMovie in plexMovies)
                {
                    if (!HasWatchData(plexMovie))
                    {
                        continue;
                    }

                    var matched = matcher.MatchMovie(plexMovie, options.UseTitleYearFallbackMatch);
                    if (matched == null)
                    {
                        result.ItemsUnmatched++;
                        _logger.Debug("No Emby match for Plex movie '{0}' ({1})", plexMovie.Title, plexMovie.Year);
                        continue;
                    }

                    if (ApplyUserData(embyUser, matched, plexMovie, options))
                    {
                        result.MoviesUpdated++;
                    }
                }
            }

            foreach (var sectionKey in showSectionKeys)
            {
                cancellationToken.ThrowIfCancellationRequested();

                IReadOnlyList<PlexMetadata> plexShows;
                try
                {
                    plexShows = await plexClient.GetAllShowsAsync(sectionKey, effectiveToken, cancellationToken).ConfigureAwait(false);
                }
                catch (PlexClientException ex)
                {
                    _logger.Warn(
                        "Skipping show section {0} for Plex user '{1}': {2}", sectionKey, mapping.PlexUsername, ex.Message);
                    result.Warnings.Add($"Plex user '{mapping.PlexUsername}' has no access to show section {sectionKey}, skipped.");
                    continue;
                }

                foreach (var plexShow in plexShows)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var matchedSeries = matcher.MatchSeries(plexShow, options.UseTitleYearFallbackMatch);
                    if (matchedSeries == null)
                    {
                        _logger.Debug("No Emby match for Plex show '{0}' ({1})", plexShow.Title, plexShow.Year);
                        continue;
                    }

                    if (!episodesBySeriesId.TryGetValue(matchedSeries.InternalId, out var embyEpisodes) || embyEpisodes.Count == 0)
                    {
                        continue;
                    }

                    IReadOnlyList<PlexMetadata> plexEpisodes;
                    try
                    {
                        plexEpisodes = await plexClient
                            .GetAllEpisodesForShowAsync(plexShow.RatingKey, effectiveToken, cancellationToken)
                            .ConfigureAwait(false);
                    }
                    catch (PlexClientException ex)
                    {
                        _logger.Warn(
                            "Skipping episodes for '{0}' for Plex user '{1}': {2}", plexShow.Title, mapping.PlexUsername, ex.Message);
                        continue;
                    }

                    foreach (var plexEpisode in plexEpisodes)
                    {
                        if (!HasWatchData(plexEpisode))
                        {
                            continue;
                        }

                        var matchedEpisode = embyEpisodes.FirstOrDefault(e =>
                            e.ParentIndexNumber == plexEpisode.ParentIndex && e.IndexNumber == plexEpisode.Index);

                        if (matchedEpisode == null)
                        {
                            result.ItemsUnmatched++;
                            _logger.Debug(
                                "No Emby episode match for '{0}' S{1}E{2}",
                                plexShow.Title, plexEpisode.ParentIndex, plexEpisode.Index);
                            continue;
                        }

                        if (ApplyUserData(embyUser, matchedEpisode, plexEpisode, options))
                        {
                            result.EpisodesUpdated++;
                        }
                    }
                }
            }
        }

        private static bool HasWatchData(PlexMetadata item) =>
            item.IsWatched || (item.ViewOffset.HasValue && item.ViewOffset.Value > 0);

        private bool ApplyUserData(User embyUser, BaseItem embyItem, PlexMetadata plexItem, SyncOptions options)
        {
            UserItemData userData;
            try
            {
                userData = _userDataManager.GetUserData(embyUser, embyItem);
            }
            catch (Exception ex)
            {
                _logger.Warn("Could not read Emby user data for '{0}': {1}", embyItem.Name, ex.Message);
                return false;
            }

            var changed = false;
            var plexWatched = plexItem.IsWatched;

            if (plexWatched && !userData.Played)
            {
                userData.Played = true;
                changed = true;
            }
            else if (!plexWatched && userData.Played && options.OverwriteUnwatchedOnEmby)
            {
                userData.Played = false;
                changed = true;
            }

            if (options.SyncPlayCount)
            {
                var playCount = Math.Max(plexItem.ViewCount ?? 0, userData.PlayCount);
                if (playCount != userData.PlayCount)
                {
                    userData.PlayCount = playCount;
                    changed = true;
                }
            }

            if (plexItem.LastViewedAt.HasValue)
            {
                var plexLast = DateTimeOffset.FromUnixTimeSeconds(plexItem.LastViewedAt.Value);
                var newest = userData.LastPlayedDate.HasValue && userData.LastPlayedDate.Value > plexLast
                    ? userData.LastPlayedDate.Value
                    : plexLast;

                if (userData.LastPlayedDate != newest)
                {
                    userData.LastPlayedDate = newest;
                    changed = true;
                }
            }

            if (options.SyncResumePosition && !plexWatched && plexItem.ViewOffset.HasValue && plexItem.ViewOffset.Value > 0)
            {
                var ticks = TimeSpan.FromMilliseconds(plexItem.ViewOffset.Value).Ticks;
                if (userData.PlaybackPositionTicks != ticks)
                {
                    userData.PlaybackPositionTicks = ticks;
                    changed = true;
                }
            }
            else if (plexWatched && userData.PlaybackPositionTicks != 0)
            {
                userData.PlaybackPositionTicks = 0;
                changed = true;
            }

            if (!changed)
            {
                return false;
            }

            try
            {
                _userDataManager.SaveUserData(embyUser, embyItem, userData, UserDataSaveReason.Import, CancellationToken.None);
                return true;
            }
            catch (Exception ex)
            {
                _logger.Warn("Failed to save Emby user data for '{0}': {1}", embyItem.Name, ex.Message);
                return false;
            }
        }
    }
}
