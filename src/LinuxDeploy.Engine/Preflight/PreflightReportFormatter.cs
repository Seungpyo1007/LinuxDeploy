using System.Collections.Generic;
using System.Text;

namespace LinuxDeploy.Engine.Preflight
{
    /// <summary>Renders preflight results as plain text for logs and bug reports.</summary>
    public static class PreflightReportFormatter
    {
        public static string Format(string coreVersion, IReadOnlyList<PreflightCheck> checks)
        {
            var text = new StringBuilder();
            text.AppendLine("LinuxDeploy preflight report");
            text.AppendLine("Core version: " + coreVersion);
            text.AppendLine();

            foreach (PreflightCheck check in checks)
            {
                text.AppendLine("[" + Label(check.Status) + "] " + check.Name);
                text.AppendLine("    " + check.Detail);
            }

            return text.ToString();
        }

        private static string Label(CheckStatus status)
        {
            switch (status)
            {
                case CheckStatus.Pass:
                    return "PASS";
                case CheckStatus.Warning:
                    return "WARN";
                default:
                    return "BLOCK";
            }
        }
    }
}
