namespace LinuxDeploy.App.Preflight
{
    public enum CheckStatus
    {
        /// <summary>Nothing to do.</summary>
        Pass,

        /// <summary>Installation can continue, but the user should know about it.</summary>
        Warning,

        /// <summary>Installation must not continue until this is resolved.</summary>
        Blocked,
    }

    /// <summary>One evaluated preflight requirement.</summary>
    public sealed class PreflightCheck
    {
        public PreflightCheck(string name, CheckStatus status, string detail)
        {
            Name = name;
            Status = status;
            Detail = detail;
        }

        public string Name { get; }

        public CheckStatus Status { get; }

        public string Detail { get; }
    }
}
