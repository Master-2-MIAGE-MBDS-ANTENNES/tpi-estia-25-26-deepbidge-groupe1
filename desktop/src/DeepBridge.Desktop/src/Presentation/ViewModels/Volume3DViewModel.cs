using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using DeepBridge.Dicom.Domain.Models;
using DeepBridge.Dicom.Domain.Volume;

namespace DeepBridge.Desktop.Presentation.ViewModels;

public partial class Volume3DViewModel : ObservableObject
{
    [ObservableProperty]
    private string _statusText = "Construction du nuage de points...";

    public VolumePointCloud? PointCloud { get; private set; }

    public async Task BuildAsync(DicomMetadata[] dicoms, int minSlice, int maxSlice)
    {
        try
        {
            PointCloud = await Task.Run(() => VolumePointCloudBuilder.Build(dicoms, minSlice, maxSlice));
            StatusText = $"{PointCloud.PointCount:N0} points — coupes {minSlice} a {maxSlice}";
        }
        catch (Exception ex)
        {
            StatusText = $"Erreur pendant la construction du volume : {ex.Message}";
        }
    }
}
