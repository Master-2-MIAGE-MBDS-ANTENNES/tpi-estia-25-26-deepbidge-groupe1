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
    public void ResetSettings_RestoresDisplayDefaults()
    {
        var viewModel = new Volume3DViewModel
        {
            HuCenter = -500, HuWidth = 200, VoxelOpacity = 0.2f,
            PointSize = 10, PaletteIndex = 3, PlaneEnabled = true, ShowCarotidOverlay = false,
        };
        viewModel.InitializeRange(50, 5, 40);

        viewModel.ResetSettingsCommand.Execute(null);

        Assert.Equal(300f, viewModel.HuCenter);
        Assert.Equal(700f, viewModel.HuWidth);
        Assert.Equal(0.72f, viewModel.VoxelOpacity);
        Assert.Equal(0, viewModel.PaletteIndex);
        Assert.True(viewModel.ShowCarotidOverlay);
        Assert.False(viewModel.PlaneEnabled);
        Assert.Equal(1, viewModel.MinimumSlice);
        Assert.Equal(50, viewModel.MaximumSlice);
    }
}
