using LinuxDeploy.Engine.Localization;

namespace LinuxDeploy.Engine.Preflight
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
        public PreflightCheck(string name, string term, CheckStatus status, string detail,
            string help = null, bool handledAutomatically = false)
        {
            Name = name;
            Term = term;
            Status = status;
            Detail = detail;
            Help = help;
            HandledAutomatically = handledAutomatically;
        }

        /// <summary>What is checked, in everyday words.</summary>
        public string Name { get; }

        /// <summary>The technical name of what is checked.</summary>
        public string Term { get; }

        public CheckStatus Status { get; }

        public string Detail { get; }

        /// <summary>Steps the user can follow to resolve the check, or null.</summary>
        public string Help { get; }

        /// <summary>
        /// True for a warning the installer takes care of itself, as opposed
        /// to one the user has to act on.
        /// </summary>
        public bool HandledAutomatically { get; }

        public string TermLine => L.F("Check_Term", Term);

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
