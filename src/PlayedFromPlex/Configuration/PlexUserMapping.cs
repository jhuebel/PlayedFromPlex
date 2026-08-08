namespace PlayedFromPlex.Configuration
{
    public class PlexUserMapping
    {
        public string PlexUserId { get; set; } = string.Empty;

        public string PlexUsername { get; set; } = string.Empty;

        public bool IsHomeUser { get; set; }

        // A friend: a separate Plex account (not part of the owner's Home) the server's
        // libraries have been shared with.
        public bool IsFriend { get; set; }

        public string EmbyUserId { get; set; } = string.Empty;

        public string EmbyUserName { get; set; } = string.Empty;
    }
}
