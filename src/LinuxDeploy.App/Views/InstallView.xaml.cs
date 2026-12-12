using System.Collections.Generic;
using System.Windows.Controls;
using LinuxDeploy.App.Interop;
using LinuxDeploy.App.Localization;
using LinuxDeploy.App.Wizard;

namespace LinuxDeploy.App.Views
{
    public partial class InstallView : UserControl, IWizardStep
    {
        public InstallView()
        {
            InitializeComponent();
        }

        public string Title => L.T("Install_Title");

        public string Subtitle => L.T("Install_Subtitle");

        public void Enter(WizardState state)
        {
            var stages = new List<string>
            {
                L.T("Stage_Download"),
                L.T("Stage_Verify"),
            };

            if (state.Report.FastStartup == TriState.Yes)
            {
                stages.Add(L.T("Stage_FastStartup"));
            }

            stages.Add(L.T("Stage_Shrink"));
            stages.Add(L.T("Stage_Partitions"));
            stages.Add(L.T("Stage_BootEntry"));
            stages.Add(L.T("Stage_Restart"));
            StageList.ItemsSource = stages;
        }

        public string Leave(WizardState state)
        {
            return null;
        }
    }
}
