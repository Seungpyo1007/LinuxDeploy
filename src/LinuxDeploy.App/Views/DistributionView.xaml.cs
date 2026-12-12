using System.Windows.Controls;
using LinuxDeploy.App.Wizard;

namespace LinuxDeploy.App.Views
{
    public partial class DistributionView : UserControl, IWizardStep
    {
        public DistributionView()
        {
            InitializeComponent();
        }

        public string Title => "Choose a distribution";

        public string Subtitle =>
            "The official installer image is downloaded and verified before anything is changed.";

        public void Enter(WizardState state)
        {
        }

        public string Leave(WizardState state)
        {
            state.Distribution = "Arch Linux";
            state.Mirror = (string)((ComboBoxItem)MirrorBox.SelectedItem).Content;
            return null;
        }
    }
}
