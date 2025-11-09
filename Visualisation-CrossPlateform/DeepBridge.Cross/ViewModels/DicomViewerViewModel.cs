using System.ComponentModel;

namespace DeepBridge.Cross.ViewModels;

public class DicomViewerViewModel : INotifyPropertyChanged
{
    #region _currentSlice
    private int _currentSlice = 0;
    public int CurrentSlice
    {
        get => _currentSlice;
        set
        {
            if (_currentSlice != value)
            {
                _currentSlice = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentSlice)));
            }
        }
    }
    #endregion
    
    #region _slicesCount
    private int _slicesCount = 0;
    public int SlicesCount
    {
        get => _slicesCount;
        set
        {
            if (_slicesCount != value)
            {
                _slicesCount = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SlicesCount)));
            }
        }
    }
    #endregion
    
    #region _windowWidth
    private int _windowWidth = 0;
    public int WindowWidth
    {
        get => _windowWidth;
        set
        {
            if (_windowWidth != value)
            {
                _windowWidth = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(WindowWidth)));
            }
        }
    }
    #endregion
    
    #region _windowCenter
    private int _windowCenter = 0;
    public int WindowCenter
    {
        get => _windowCenter;
        set
        {
            if (_windowCenter != value)
            {
                _windowCenter = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(WindowCenter)));
            }
        }
    }
    #endregion

    #region _minSlice
    private int _minSlice = 0;
    public int MinSlice
    {
        get => _minSlice;
        set
        {
            if (_minSlice != value)
            {
                _minSlice = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(MinSlice)));
            }
        }
    }
    #endregion

    #region _maxSlice
    private int _maxSlice = 0;
    public int MaxSlice
    {
        get => _maxSlice;
        set
        {
            if (_maxSlice != value)
            {
                _maxSlice = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(MaxSlice)));
            }
        }
    }
    #endregion
    
    public event PropertyChangedEventHandler? PropertyChanged;
}