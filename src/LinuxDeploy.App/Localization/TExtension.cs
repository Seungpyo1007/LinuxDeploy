using System;
using System.Windows.Data;
using System.Windows.Markup;

namespace LinuxDeploy.App.Localization
{
    /// <summary>
    /// XAML shorthand for localized text: <c>Text="{l:T Setup_UserName}"</c>.
    /// The value follows the current language.
    /// </summary>
    [MarkupExtensionReturnType(typeof(object))]
    public sealed class TExtension : MarkupExtension
    {
        public TExtension(string key)
        {
            Key = key;
        }

        [ConstructorArgument("key")]
        public string Key { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            var binding = new Binding("[" + Key + "]")
            {
                Source = Localizer.Instance,
                Mode = BindingMode.OneWay,
            };
            return binding.ProvideValue(serviceProvider);
        }
    }
}
