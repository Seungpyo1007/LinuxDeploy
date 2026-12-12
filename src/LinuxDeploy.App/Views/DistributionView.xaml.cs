using System.Windows.Controls;
using LinuxDeploy.App.Localization;
using LinuxDeploy.App.Wizard;

namespace LinuxDeploy.App.Views
{
    public partial class DistributionView : UserControl, IWizardStep
    {
        public DistributionView()
        {
            InitializeComponent();
        }

        public string Title => L.T("Dist_Title");

        public string Subtitle => L.T("Dist_Subtitle");

        public void Enter(WizardState state)
        {
            L.Refresh(MirrorBox);
        }

        public string Leave(WizardState state)
        {
            state.Distribution = "Arch Linux";
            state.Mirror = L.SelectedId(MirrorBox);
            return null;
        }
    }
}
