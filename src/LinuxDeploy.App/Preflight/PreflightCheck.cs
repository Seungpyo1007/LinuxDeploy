using LinuxDeploy.App.Localization;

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
        public PreflightCheck(string name, CheckStatus status, string detail, bool handledAutomatically = false)
        {
            Name = name;
            Status = status;
            Detail = detail;
            HandledAutomatically = handledAutomatically;
        }

        public string Name { get; }

        public CheckStatus Status { get; }

        public string Detail { get; }

        /// <summary>
        /// True for a warning the installer takes care of itself, as opposed
        /// to one the user has to act on.
        /// </summary>
        public bool HandledAutomatically { get; }

        /// <summary>Who has to do something about this check.</summary>
        public string Responsibility
        {
            get
            {
                switch (Status)
                {
                    case CheckStatus.Pass:
                        return L.T("Check_Who_Passed");
                    case CheckStatus.Blocked:
                        return L.T("Check_Who_Blocked");
                    default:
                        return L.T(HandledAutomatically ? "Check_Who_Handled" : "Check_Who_You");
                }
            }
        }
    }
}
