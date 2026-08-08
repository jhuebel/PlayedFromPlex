namespace PlayedFromPlex.Sync
{
    // Subset of PluginConfiguration needed at sync time, decoupling the engine from the
    // config type so it isn't tied to plugin bootstrap concerns.
    public class SyncOptions
    {
        public bool SyncResumePosition { get; set; } = true;

        public bool SyncPlayCount { get; set; } = true;

        public bool OverwriteUnwatchedOnEmby { get; set; }

        public bool UseTitleYearFallbackMatch { get; set; } = true;
    }
}
