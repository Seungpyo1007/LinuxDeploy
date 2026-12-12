using System.Collections.Generic;
using System.Windows.Controls;
using LinuxDeploy.App.Interop;
using LinuxDeploy.App.Wizard;

namespace LinuxDeploy.App.Views
{
    public partial class InstallView : UserControl, IWizardStep
    {
        public InstallView()
        {
            InitializeComponent();
        }

        public string Title => "Preparing the installer";

        public string Subtitle => "These are the stages the installation will run through.";

        public void Enter(WizardState state)
        {
            var stages = new List<string>
            {
                "Download the installer image",
                "Verify checksum and signature",
            };

            if (state.Report.FastStartup == TriState.Yes)
            {
                stages.Add("Prepare Windows: turn off Fast Startup");
            }

            stages.Add("Shrink the Windows volume");
            stages.Add("Create partitions and copy the installer");
            stages.Add("Add the one-time boot entry");
            stages.Add("Restart into the installer");
            StageList.ItemsSource = stages;
        }

        public string Leave(WizardState state)
        {
            return null;
        }
    }
}
