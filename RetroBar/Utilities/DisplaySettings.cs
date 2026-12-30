using System.Collections.Generic;

namespace RetroBar.Utilities
{
    /// <summary>
    /// What one display has different from the others. Anything that is null is the same as in the other settings.
    /// </summary>
    public sealed class DisplaySettings
    {
        /// <summary>
        /// From <see cref="MonitorIdentifier"/>.
        /// </summary>
        public string Monitor { get; set; }

        public int? RowCount { get; set; }

        public bool? ShowStartButton { get; set; }

        public bool? ShowQuickLaunch { get; set; }

        public bool? ShowNotifyIcons { get; set; }

        public bool? ShowClock { get; set; }

        /// <summary>
        /// The files of the Quick Launch icons that do not show on this display.
        /// </summary>
        public List<string> HiddenQuickLaunchItems { get; set; }

        public DisplaySettings Clone()
        {
            return (DisplaySettings)MemberwiseClone();
        }
    }
}
