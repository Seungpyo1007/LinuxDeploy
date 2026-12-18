using System.Collections.Generic;
using System.Linq;

namespace LinuxDeploy.Engine.Hardware
{
    /// <summary>What to expect from a part in Linux.</summary>
    public enum Expectation
    {
        /// <summary>Somebody saw it work on this model.</summary>
        Confirmed,

        /// <summary>Linux lists it as supported.</summary>
        Works,

        /// <summary>Nothing is known. Never presented as working.</summary>
        Unknown,

        /// <summary>Known not to be supported.</summary>
        No,
    }

    /// <summary>A part of the computer together with what the rules say about it.</summary>
    public sealed class HardwarePart
    {
        internal HardwarePart(HardwareDevice device, HardwareRule rule, Expectation expectation)
        {
            Device = device;
            Rule = rule;
            Expectation = expectation;
        }

        public HardwareDevice Device { get; }

        public HardwareRule Rule { get; }

        public Expectation Expectation { get; }

        /// <summary>For example "wifi".</summary>
        public string Kind => Rule.Kind;
    }

    /// <summary>All parts the rules know something about.</summary>
    public sealed class HardwareResult
    {
        internal HardwareResult(IList<HardwarePart> parts)
        {
            Parts = parts;
        }

        public IList<HardwarePart> Parts { get; }

        /// <summary>
        /// True when there are network devices and none is expected to work:
        /// the installer downloads the system and could not.
        /// </summary>
        public bool NetworkMissing
        {
            get
            {
                List<HardwarePart> network = Parts.Where(part => part.Kind == "wifi" || part.Kind == "ethernet").ToList();
                return network.Count > 0 && network.All(part => part.Expectation > Expectation.Works);
            }
        }

        /// <summary>The packages the parts need, each once.</summary>
        public IList<string> Packages(bool desktop)
        {
            return Parts.Where(part => desktop || !part.Rule.NeedsDesktop)
                .SelectMany(part => part.Rule.Packages).Distinct().ToList();
        }
    }
}
