using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using DeepBridge.Desktop.Infrastructure.Preferences;
using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Presentation.Views;

public partial class MainWindow : ShadUI.Window
{
    public MainWindow()
    {
        InitializeComponent();

        // The one thing a view model cannot do on its own: open a system picker. Navigation,
        // loading and analysis all live in ShellViewModel.
        DataContext = new ShellViewModel(new JsonPreferencesStore(), PickFolderAsync);
    }

    private async Task<string?> PickFolderAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choisir le dossier parent des séries",
            AllowMultiple = false,
        });

        return folders.Count > 0 ? folders[0].Path.LocalPath : null;
    }
}
