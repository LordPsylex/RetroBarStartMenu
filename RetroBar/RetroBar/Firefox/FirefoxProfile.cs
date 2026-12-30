using System;

namespace RetroBar.Firefox
{
    /// <summary>
    /// A folder in which Firefox keeps the settings of someone.
    /// </summary>
    internal sealed class FirefoxProfile
    {
        public string Name { get; init; }

        public string Folder { get; init; }

        public string Version { get; init; }

        public DateTime LastUsed { get; init; }

        public override string ToString()
        {
            return Version == null ? Name : $"{Name} ({Version})";
        }
    }

    /// <summary>
    /// The files that a profile had before a change.
    /// </summary>
    internal sealed class FirefoxBackup
    {
        public string Folder { get; init; }

        public DateTimeOffset Time { get; init; }

        // What was in use, such as the name of a theme
        public string Description { get; init; }

        public string Hash { get; init; }

        public override string ToString()
        {
            return $"{Time.LocalDateTime:g} - {Description}";
        }
    }
}
