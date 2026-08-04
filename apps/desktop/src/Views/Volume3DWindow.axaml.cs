using Avalonia.Controls;
using DeepBridge.DicomCore.Models;
using DeepBridge.Desktop.ViewModels;

namespace DeepBridge.Desktop.Views;

public partial class Volume3DWindow : Window
{
    private DicomMetadata[] _dicoms = [];
    private int _minSlice;
    private int _maxSlice;

    // Constructeur sans parametre requis par le chargeur XAML d'Avalonia (previewer/hot reload).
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
