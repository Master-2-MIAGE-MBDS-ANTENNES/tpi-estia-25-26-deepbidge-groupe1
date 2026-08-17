using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using DeepBridge.Dicom.Models;
using DeepBridge.Dicom.Volume;

namespace DeepBridge.Desktop.Presentation.ViewModels;

public partial class Volume3DViewModel : ObservableObject
{
    [ObservableProperty]
    private string _statusText = "Construction du nuage de points...";

    /// <summary>Bound straight to the GL control's styled property.</summary>
    [ObservableProperty]
    private VolumePointCloud? _pointCloud;

    // Rebuilding is measured in minutes on a long range, so a range already built is not built
    // again when the view is toggled back on.
    private (int Min, int Max)? _built;

    public async Task BuildAsync(DicomMetadata[] dicoms, int minSlice, int maxSlice)
    {
        if (_built == (minSlice, maxSlice))
        {
            return;
        }

        _built = (minSlice, maxSlice);
        try
        {
            PointCloud = await Task.Run(() => VolumePointCloudBuilder.Build(dicoms, minSlice, maxSlice));
            StatusText = $"{PointCloud.PointCount:N0} points — coupes {minSlice} à {maxSlice}";
        }
        catch (Exception ex)
        {
            _built = null;
            StatusText = $"Erreur pendant la construction du volume : {ex.Message}";
        }
    }
}
