using System.Numerics;
using DeepBridge.Dicom.Models;
using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Tests;

public class Volume3DViewModelTests
{
    [Fact]
    public void Range_IsInitializedOnce_ThenCanDiverge()
    {
        var viewModel = new Volume3DViewModel();
        viewModel.InitializeRange(100, 20, 80);
        viewModel.MinimumSlice = 30;
        viewModel.MaximumSlice = 60;
        viewModel.InitializeRange(100, 10, 90);

        Assert.Equal(30, viewModel.MinimumSlice);
        Assert.Equal(60, viewModel.MaximumSlice);
        Assert.Equal(29, viewModel.MinimumSliceIndex);
        Assert.Equal(59, viewModel.MaximumSliceIndex);

        viewModel.ResetRangeFromAnalysisCommand.Execute(null);
        Assert.Equal(10, viewModel.MinimumSlice);
        Assert.Equal(90, viewModel.MaximumSlice);
    }

    [Fact]
    public void AnalysisRangeUpdates_DoNotInitializeFromAPartialLoad()
    {
        var viewModel = new Volume3DViewModel();
        viewModel.UpdateAnalysisRange(100, 1, 1);
        viewModel.UpdateAnalysisRange(100, 20, 80);

        viewModel.InitializeRange(100, 20, 80);

        Assert.Equal(20, viewModel.MinimumSlice);
        Assert.Equal(80, viewModel.MaximumSlice);
    }

    [Fact]
    public async Task ApplyCutLine_AfterVolumeBuild_ActivatesThe3DPlane()
    {
        var slice = CreateSlice();
        var viewModel = new Volume3DViewModel();

        await viewModel.BuildAsync([slice]);
        bool applied = viewModel.ApplyCutLine(
            slice, 0, 1, new Vector2(0, 0.5f), new Vector2(1, 0.5f));

        Assert.True(applied);
        Assert.True(viewModel.PlaneEnabled);
        Assert.NotNull(viewModel.PointCloud);
    }

    [Fact]
    public async Task GraphicsQualityChange_RebuildsFromCoarseToOnePointPerPixel()
    {
        var viewModel = new Volume3DViewModel();
        await viewModel.BuildAsync([CreateSlice()]);

        Assert.Equal(1, viewModel.PointCloud?.PointCount);
        Assert.Equal(2, viewModel.PointCloud?.SamplingStride);

        viewModel.GraphicsQualityIndex = 2;
        for (int attempt = 0; attempt < 100 && viewModel.PointCloud?.PointCount != 4; attempt++)
        {
            await Task.Delay(10);
        }

        Assert.Equal(4, viewModel.PointCloud?.PointCount);
        Assert.Equal(1, viewModel.PointCloud?.SamplingStride);
        Assert.Contains("Maximum", viewModel.StatusText);
        Assert.Contains("pas 1", viewModel.StatusText);
    }

    [Fact]
    public void ResetSettings_RestoresDisplayDefaults()
    {
        var viewModel = new Volume3DViewModel
        {
            HuCenter = -500,
            HuWidth = 200,
            VoxelOpacity = 0.2f,
            PointSize = 10,
            PaletteIndex = 3,
            PlaneEnabled = true,
            ShowCarotidOverlay = false,
            GraphicsQualityIndex = 2,
        };
        viewModel.InitializeRange(50, 5, 40);

        viewModel.ResetSettingsCommand.Execute(null);

        Assert.Equal(300f, viewModel.HuCenter);
        Assert.Equal(700f, viewModel.HuWidth);
        Assert.Equal(0.72f, viewModel.VoxelOpacity);
        Assert.Equal(0, viewModel.PaletteIndex);
        Assert.True(viewModel.ShowCarotidOverlay);
        Assert.Equal(0, viewModel.GraphicsQualityIndex);
        Assert.False(viewModel.PlaneEnabled);
        Assert.Equal(1, viewModel.MinimumSlice);
        Assert.Equal(50, viewModel.MaximumSlice);
    }

    private static DicomMetadata CreateSlice() => new()
    {
        Rows = 2,
        Columns = 2,
        BitsAllocated = 16,
        BitsStored = 16,
        PixelRepresentation = 0,
        RescaleSlope = 1,
        RescaleIntercept = -1024,
        WindowCenter = 40,
        WindowWidth = 400,
        PixelSpacingRow = 1,
        PixelSpacingColumn = 1,
        SliceThickness = 1,
        ImageOrientationPatient = [1, 0, 0, 0, 1, 0],
        ImagePositionPatient = [0, 0, 0],
        PixelData = [20, 5, 20, 5, 20, 5, 20, 5],
    };
}
