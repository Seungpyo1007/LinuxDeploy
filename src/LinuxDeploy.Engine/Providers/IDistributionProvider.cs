using System.Collections.Generic;
using System.Threading;

namespace LinuxDeploy.Engine.Providers
{
    /// <summary>The installer image of one release (PRV-1, PRV-2).</summary>
    public sealed class ImageInfo
    {
        public string Version { get; set; }

        public string FileName { get; set; }

        /// <summary>Expected SHA-256 of the file, lowercase hexadecimal.</summary>
        public string Sha256 { get; set; }

        /// <summary>Download addresses, tried in this order.</summary>
        public IList<string> Urls { get; set; }
    }

    /// <summary>
    /// Everything that is specific to one distribution. Preflight, staging,
    /// boot entries and rollback know nothing about distributions.
    /// </summary>
    public interface IDistributionProvider
    {
        string Id { get; }

        string Name { get; }

        /// <summary>Looks up the current release. Needs the network.</summary>
        ImageInfo FindImage(string mirror, CancellationToken cancellation);

        /// <summary>
        /// Builds what goes onto the staging partition next to the contents
        /// of the image: the unattended installer and its settings (PRV-3,
        /// PRV-4).
        /// </summary>
        StagingContent BuildStaging(StagingRequest request);
    }
}
