using Avalonia.Controls;
using DeepBridge.Dicom.Domain.Models;
using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Presentation.Views;

public partial class Volume3DWindow : Window
{
    private DicomMetadata[] _dicoms = [];
    private int _minSlice;
    private int _maxSlice;

    // Parameterless constructor required by the Avalonia XAML loader.
    public Volume3DWindow()
    {
        InitializeComponent();
        DataContext = new Volume3DViewModel();
    }

    public Volume3DWindow(DicomMetadata[] dicoms, int minSlice, int maxSlice) : this()
    {
        _dicoms = dicoms;
        _minSlice = minSlice;
        _maxSlice = maxSlice;

        var ctx = (Volume3DViewModel)DataContext!;
        ctx.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Volume3DViewModel.StatusText))
            {
                StatusText.Text = ctx.StatusText;
            }
        };

        Opened += async (_, _) =>
        {
            await ctx.BuildAsync(_dicoms, _minSlice, _maxSlice);
            Volume3D.PointCloud = ctx.PointCloud;
        };
    }
}
