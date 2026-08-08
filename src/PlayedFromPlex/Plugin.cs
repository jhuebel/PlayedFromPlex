using System;
using System.Collections.Generic;
using System.IO;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Drawing;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using PlayedFromPlex.Configuration;

namespace PlayedFromPlex
{
    // IHasThumbImage comes from MediaBrowser.Common.Plugins in this SDK version, not Model.Drawing.
    public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages, IHasThumbImage
    {
        // Fixed identity for this plugin's configuration storage. Must never change across versions.
        private readonly Guid _id = new Guid("fe747a98-6620-4f40-9a27-53a44f3bd32f");

        public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
            : base(applicationPaths, xmlSerializer)
        {
            Instance = this;
        }

        public static Plugin Instance { get; private set; }

        public override string Name => "Played From Plex";

        public override Guid Id => _id;

        public override string Description =>
            "One-way sync of played status, resume position, and play counts from Plex Media Server into Emby.";

        public PluginConfiguration PluginConfiguration => Configuration;

        public IEnumerable<PluginPageInfo> GetPages()
        {
            return new[]
            {
                new PluginPageInfo
                {
                    Name = "playedfromplex",
                    EmbeddedResourcePath = GetType().Namespace + ".Configuration.configPage.html"
                },
                new PluginPageInfo
                {
                    // Referenced by the html page's data-controller="__plugin/playedfromplexjs".
                    // Not a navigable page itself, just a fetchable AMD controller module.
                    Name = "playedfromplexjs",
                    EmbeddedResourcePath = GetType().Namespace + ".Configuration.configPage.js"
                }
            };
        }

        public Stream GetThumbImage()
        {
            var type = GetType();
            return type.Assembly.GetManifestResourceStream(type.Namespace + ".thumb.png");
        }

        public ImageFormat ThumbImageFormat => ImageFormat.Png;
    }
}
