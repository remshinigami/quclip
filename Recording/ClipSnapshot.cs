using System;
using System.Collections.Generic;

namespace Quclip.Recording
{
    /// <summary>A frozen set of TS segment files (plus an optional copy of the in-progress segment).</summary>
    public sealed class ClipSnapshot
    {
        public IList<string> Files { get; private set; }
        public string TempDirectory { get; private set; }
        public int RequestedSeconds { get; private set; }
        public double CompleteSeconds { get; private set; }
        public bool IsShort { get; private set; }

        internal RollingBuffer Owner { get; private set; }
        internal bool Released { get; set; }

        internal ClipSnapshot(RollingBuffer owner, IList<string> files, string tempDirectory,
            int requestedSeconds, double completeSeconds, bool isShort)
        {
            Owner = owner;
            Files = files;
            TempDirectory = tempDirectory;
            RequestedSeconds = requestedSeconds;
            CompleteSeconds = completeSeconds;
            IsShort = isShort;
        }
    }
}
