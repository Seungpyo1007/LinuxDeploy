namespace LinuxDeploy.Engine.Localization
{
    /// <summary>Short forms for looking up localized text from code.</summary>
    public static class L
    {
        public static string T(string key)
        {
            return Localizer.Instance[key];
        }

        public static string F(string key, params object[] arguments)
        {
            return Localizer.Instance.Format(key, arguments);
        }
    }
}
