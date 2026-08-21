using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeepBridge.Dicom.Models;
using DeepBridge.Dicom.Volume;

namespace DeepBridge.Desktop.Presentation.ViewModels;

public partial class Volume3DViewModel : ObservableObject
{
    [ObservableProperty] private string _statusText = "Construction du volume...";
    [ObservableProperty] private VolumePointCloud? _pointCloud;
    [ObservableProperty] private float _huCenter = 300f;
    [ObservableProperty] private float _huWidth = 700f;
    [ObservableProperty] private float _voxelOpacity = 0.72f;
    [ObservableProperty] private float _pointSize = 5f;
    [ObservableProperty] private int _paletteIndex;
    [ObservableProperty] private int _minimumSlice = 1;
    [ObservableProperty] private int _maximumSlice = 1;
    [ObservableProperty] private int _totalSlices = 1;
    [ObservableProperty] private bool _planeEnabled;
    [ObservableProperty] private float _planeAzimuth;
    [ObservableProperty] private float _planeElevation;
    [ObservableProperty] private float _planeOffsetMm;
    [ObservableProperty] private bool _planeFlipped;
    [ObservableProperty] private int _cameraResetVersion;
    [ObservableProperty] private bool _showCarotidOverlay = true;

    public IReadOnlyList<string> PaletteOptions { get; } =
        ["Os", "Niveaux de gris", "Angiographie", "Thermique"];

    public int MinimumSliceIndex => Math.Max(0, MinimumSlice - 1);
    public int MaximumSliceIndex => Math.Max(MinimumSliceIndex, MaximumSlice - 1);
    public string RangeLabel => $"Coupes {MinimumSlice} à {MaximumSlice}";
    public bool HasCarotidOverlay => PointCloud?.CarotidPointCount > 0;

    private CancellationTokenSource? _buildCancellation;
    private int _buildVersion;
    private bool _rangeInitialized;
    private int _analysisMinimum = 1;
    private int _analysisMaximum = 1;

    public void UpdateAnalysisRange(int totalSlices, int analysisMinimum, int analysisMaximum)
    {
        TotalSlices = Math.Max(1, totalSlices);
        _analysisMinimum = Math.Clamp(analysisMinimum, 1, TotalSlices);
        _analysisMaximum = Math.Clamp(analysisMaximum, _analysisMinimum, TotalSlices);
    }

    public void InitializeRange(int totalSlices, int analysisMinimum, int analysisMaximum)
    {
        UpdateAnalysisRange(totalSlices, analysisMinimum, analysisMaximum);
        if (_rangeInitialized) return;
        MinimumSlice = _analysisMinimum;
        MaximumSlice = _analysisMaximum;
        _rangeInitialized = true;
    }

    public async Task BuildAsync(
        DicomMetadata[] dicoms,
        IReadOnlyList<VolumeMask>? masks = null,
        CancellationToken cancellationToken = default)
    {
        if (dicoms.Length == 0) return;

        _buildCancellation?.Cancel();
        _buildCancellation?.Dispose();
        _buildCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = _buildCancellation.Token;
        int version = ++_buildVersion;
        StatusText = "Construction du volume HU...";
        try
        {
            var cloud = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                var result = VolumePointCloudBuilder.Build(
                    dicoms, 0, dicoms.Length - 1, pixelStride: 2,
                    preserveAllVoxels: true, masks: masks);
                token.ThrowIfCancellationRequested();
                return result;
            }, token);

            if (version != _buildVersion) return;
            PointCloud = cloud;
            OnPropertyChanged(nameof(HasCarotidOverlay));
            StatusText = cloud.CarotidPointCount > 0
                ? $"{cloud.PointCount:N0} voxels - {cloud.CarotidPointCount:N0} points carotidiens"
                : $"{cloud.PointCount:N0} voxels - segmentation 3D indisponible";
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            if (version == _buildVersion)
            {
                StatusText = $"Erreur pendant la construction du volume : {ex.Message}";
            }
        }
    }

    public bool ApplyCutLine(
        DicomMetadata slice,
        int sliceIndex,
        int sliceCount,
        Vector2 start,
        Vector2 end)
    {
        if (PointCloud is null) return false;
        var parameters = VolumePlaneFactory.FromSliceLine(
            slice, sliceIndex, sliceCount, start, end, PointCloud.Transform);
        if (parameters is not { } plane) return false;
        PlaneAzimuth = plane.AzimuthDegrees;
        PlaneElevation = plane.ElevationDegrees;
        PlaneOffsetMm = plane.OffsetMillimetres;
        PlaneFlipped = false;
        PlaneEnabled = true;
        return true;
    }

    partial void OnMinimumSliceChanged(int value)
    {
        int clamped = Math.Clamp(value, 1, Math.Max(1, TotalSlices));
        if (clamped != value) MinimumSlice = clamped;
        if (MaximumSlice < clamped) MaximumSlice = clamped;
        OnPropertyChanged(nameof(MinimumSliceIndex));
        OnPropertyChanged(nameof(MaximumSliceIndex));
        OnPropertyChanged(nameof(RangeLabel));
    }

    partial void OnMaximumSliceChanged(int value)
    {
        int clamped = Math.Clamp(value, MinimumSlice, Math.Max(MinimumSlice, TotalSlices));
        if (clamped != value) MaximumSlice = clamped;
        OnPropertyChanged(nameof(MaximumSliceIndex));
        OnPropertyChanged(nameof(RangeLabel));
    }

    [RelayCommand]
    private void FlipPlane() => PlaneFlipped = !PlaneFlipped;

    [RelayCommand]
    private void ResetPlane()
    {
        PlaneEnabled = false;
        PlaneAzimuth = PlaneElevation = PlaneOffsetMm = 0f;
        PlaneFlipped = false;
    }

    [RelayCommand]
    private void ResetCamera() => CameraResetVersion++;

    [RelayCommand]
    private void ResetSettings()
    {
        HuCenter = 300f;
        HuWidth = 700f;
        VoxelOpacity = 0.72f;
        PointSize = 5f;
        PaletteIndex = 0;
        ShowCarotidOverlay = true;
        MinimumSlice = 1;
        MaximumSlice = TotalSlices;
        ResetPlane();
        ResetCamera();
    }

    [RelayCommand]
    private void ResetRangeFromAnalysis()
    {
        MinimumSlice = _analysisMinimum;
        MaximumSlice = _analysisMaximum;
    }
}
