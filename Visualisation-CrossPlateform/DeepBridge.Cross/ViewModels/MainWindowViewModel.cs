using System.Collections.ObjectModel;
using System.ComponentModel;
using DeepBridge.Core.Models;
using DeepBridge.Core.Services;

namespace DeepBridge.Cross.ViewModels;

public class MainWindowViewModel : INotifyPropertyChanged
{
    #region _defaultDirectory
    private string _defaultDirectory = string.Empty;
    public string DefaultDirectory
    {
        get => _defaultDirectory;
        set
        {
            if (_defaultDirectory != value)
            {
                _defaultDirectory = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DefaultDirectory)));
            }
        }
    }
    #endregion

    public ObservableCollection<DicomItem> Folders { get; set; } = new();
    
    #region _selectedFolder
    private string _selectedFolder = string.Empty;
    public string SelectedFolder
    {
        get => _selectedFolder;
        set
        {
            if (_selectedFolder != value)
            {
                _selectedFolder = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SelectedFolder)));
            }
        }
    }
    #endregion

    public event PropertyChangedEventHandler? PropertyChanged;
}