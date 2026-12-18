using System;
using System.Collections.Generic;
using LinuxDeploy.Engine.Install;
using LinuxDeploy.Engine.Platform;

namespace LinuxDeploy.Engine.Providers
{
    /// <summary>What a provider needs to know to prepare the staging partition.</summary>
    public sealed class StagingRequest
    {
        public InstallPlan Plan { get; set; }

        /// <summary>Paths of every file in the installer image.</summary>
        public IList<string> ImagePaths { get; set; }

        /// <summary>Returns the content of a file in the image.</summary>
        public Func<string, byte[]> ReadImageFile { get; set; }

        public PartitionInfo LinuxBoot { get; set; }

        public PartitionInfo LinuxRoot { get; set; }

        public PartitionInfo Staging { get; set; }

        /// <summary>The EFI system partition Windows starts from. Read, never written.</summary>
        public PartitionInfo WindowsEfi { get; set; }

        /// <summary>Network to hand to the installer, or null.</summary>
        public WifiNetwork Wifi { get; set; }

        /// <summary>
        /// True in a dry run: secrets are replaced by a placeholder, because
        /// the result is written to a folder instead of a partition that is
        /// wiped after the installation.
        /// </summary>
        public bool Redact { get; set; }
    }

    /// <summary>Files a provider adds to the staging partition.</summary>
    public sealed class StagingContent
    {
        /// <summary>Path on the partition, with forward slashes, and the file content.</summary>
        public IDictionary<string, byte[]> Files { get; } =
            new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Loader the one-time boot entry starts, with backslashes.</summary>
        public string BootLoaderPath { get; set; }
    }
}
