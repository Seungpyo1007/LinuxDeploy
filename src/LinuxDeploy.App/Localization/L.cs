using System.Windows.Controls;

namespace LinuxDeploy.App.Localization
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

        /// <summary>
        /// Makes a combo box redraw its selected item. The closed box keeps
        /// a copy of the item text, which goes stale when the language changes.
        /// </summary>
        public static void Refresh(ComboBox box)
        {
            int selected = box.SelectedIndex;
            box.SelectedIndex = -1;
            box.SelectedIndex = selected;
        }

        /// <summary>The language-independent id stored in a combo box item's Tag.</summary>
        public static string SelectedId(ComboBox box)
        {
            return (string)((ComboBoxItem)box.SelectedItem).Tag;
        }
    }
}
