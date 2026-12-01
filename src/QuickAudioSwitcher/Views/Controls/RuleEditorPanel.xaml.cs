using System.Windows;
using System.Windows.Controls;
using QuickAudioSwitcher.ViewModels;

namespace QuickAudioSwitcher.Views.Controls
{
    /// <summary>Create / edit an auto-switch rule. Shown as a modal overlay inside the Settings window.</summary>
    public partial class RuleEditorPanel : UserControl
    {
        public RuleEditorPanel()
        {
            InitializeComponent();
        }

        private void BrowseGame(object sender, RoutedEventArgs e)
        {
            if (DataContext is not ProfilesAndRulesTabViewModel tab) return;
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Executable (*.exe)|*.exe" };
            if (dialog.ShowDialog(Window.GetWindow(this)) == true)
                tab.RuleEditor.ProcessNamesCsv = dialog.SafeFileName;
        }
    }
}
