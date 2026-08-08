namespace PlayedFromPlex.Configuration
{
    public class PlexUserMapping
    {
        public string PlexUserId { get; set; } = string.Empty;

        public string PlexUsername { get; set; } = string.Empty;

        public bool IsHomeUser { get; set; }

        public string EmbyUserId { get; set; } = string.Empty;

        public string EmbyUserName { get; set; } = string.Empty;
    }
}
