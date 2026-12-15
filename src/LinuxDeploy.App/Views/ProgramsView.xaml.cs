using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using LinuxDeploy.App.Localization;
using LinuxDeploy.App.Programs;
using LinuxDeploy.App.Wizard;
using Microsoft.Win32;

namespace LinuxDeploy.App.Views
{
    /// <summary>Which programs are installed along with Linux.</summary>
    public partial class ProgramsView : UserControl, IWizardStep
    {
        /// <summary>A program as the page shows it.</summary>
        public sealed class ProgramItem
        {
            public ProgramEntry Entry { get; set; }

            public string GroupId { get; set; }

            public string Name => Entry.Name;

            public string About { get; set; }

            public bool Selected { get; set; }
        }

        /// <summary>A group as the page shows it.</summary>
        public sealed class GroupItem
        {
            public string Name { get; set; }

            public string About { get; set; }

            public Visibility AboutVisibility => string.IsNullOrEmpty(About) ? Visibility.Collapsed : Visibility.Visible;

            public IList<ProgramItem> Programs { get; set; }
        }

        private readonly ProgramCatalog _catalog = ProgramCatalog.BuiltIn();

        // What was ticked or cleared, by program id. Everything else is as
        // the list says.
        private readonly Dictionary<string, bool> _ticks = new Dictionary<string, bool>();

        private IList<GroupItem> _groups = new List<GroupItem>();
        private WizardState _state;
        private string _addedFile;
        private string _fileError;

        public ProgramsView()
        {
            InitializeComponent();

            string own = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ProgramCatalog.FileName);
            if (File.Exists(own))
            {
                AddFile(own);
            }
        }

        public string Title => L.T("Programs_Title");

        public string Subtitle => L.T("Programs_Subtitle");

        public void Enter(WizardState state)
        {
            _state = state;
            KeepTicks();
            Rebuild();
        }

        public string Leave(WizardState state)
        {
            KeepTicks();
            List<ProgramItem> chosen = _groups.SelectMany(group => group.Programs).Where(item => item.Selected).ToList();
            state.Programs = chosen.Select(item => item.Entry).ToList();
            state.Browser = chosen.FirstOrDefault(item => item.GroupId == ProgramCatalog.BrowserGroup)?.Entry;
            return null;
        }

        private void KeepTicks()
        {
            foreach (ProgramItem item in _groups.SelectMany(group => group.Programs))
            {
                _ticks[item.Entry.Id] = item.Selected;
            }
        }

        private void Rebuild()
        {
            string language = Localizer.Instance.Language;
            bool desktop = _state.Desktop != "none";
            _groups = _catalog.Groups
                .Select(group => new GroupItem
                {
                    Name = ProgramCatalog.TextIn(group.Name, language),
                    About = ProgramCatalog.TextIn(group.About, language),
                    Programs = group.Programs
                        .Where(program => desktop || !program.NeedsDesktop)
                        .Select(program => new ProgramItem
                        {
                            Entry = program,
                            GroupId = group.Id,
                            About = ProgramCatalog.TextIn(program.About, language),
                            Selected = _ticks.TryGetValue(program.Id, out bool ticked) ? ticked : program.Selected,
                        })
                        .ToList(),
                })
                .Where(group => group.Programs.Count > 0)
                .ToList();
            GroupList.ItemsSource = _groups;

            FileText.Text = _fileError != null ? L.F("Programs_File_Error", _fileError)
                : _addedFile != null ? L.F("Programs_File_Added", _addedFile)
                : L.T("Programs_File_Hint");
        }

        private void OnAddFile(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog { Filter = "JSON (*.json)|*.json" };
            if (dialog.ShowDialog(Window.GetWindow(this)) == true)
            {
                KeepTicks();
                AddFile(dialog.FileName);
                Rebuild();
            }
        }

        private void AddFile(string path)
        {
            try
            {
                _catalog.AddFile(path);
                _addedFile = Path.GetFileName(path);
                _fileError = null;
            }
            catch (Exception error) when (error is InvalidDataException || error is IOException || error is UnauthorizedAccessException)
            {
                _fileError = error.Message;
            }
        }
    }
}
