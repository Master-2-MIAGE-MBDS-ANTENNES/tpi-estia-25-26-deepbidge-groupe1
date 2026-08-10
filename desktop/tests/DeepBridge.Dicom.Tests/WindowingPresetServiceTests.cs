using DeepBridge.Dicom.Domain.Imaging;
using DeepBridge.Dicom.Domain.Models;

namespace DeepBridge.Dicom.Tests;

public class WindowingPresetServiceTests
{
    [Fact]
    public void Presets_ContainsCarotidPreset()
    {
        Assert.Contains(WindowingPresetService.Presets, p => p.Label == "Angiographie (Carotides)");
    }

    [Fact]
    public void GetPresetByLabel_ReturnsMatch_WhenLabelExists()
    {
        var preset = WindowingPresetService.GetPresetByLabel("Cerveau");

        Assert.NotNull(preset);
        Assert.Equal(80, preset!.Width);
        Assert.Equal(40, preset.Center);
    }

    [Fact]
    public void GetPresetByLabel_IsCaseInsensitive()
    {
        var preset = WindowingPresetService.GetPresetByLabel("cerveau");

        Assert.NotNull(preset);
    }

    [Fact]
    public void GetPresetByLabel_ReturnsNull_WhenLabelUnknown()
    {
        var preset = WindowingPresetService.GetPresetByLabel("Inexistant");

        Assert.Null(preset);
    }

    [Fact]
    public void GetAutomaticPreset_ClampsWindowWidthAndCenter()
    {
        var metadata = new DicomMetadata { PixelData = new List<byte>() };

        var preset = WindowingPresetService.GetAutomaticPreset(metadata);

        Assert.InRange(preset.Width, 50, 4000);
        Assert.InRange(preset.Center, 0, 4000);
    }

    [Fact]
    public void GetAutomaticPreset_DoesNotThrow_OnEmptyPixelData()
    {
        var metadata = new DicomMetadata { PixelData = new List<byte>() };

        var exception = Record.Exception(() => WindowingPresetService.GetAutomaticPreset(metadata));

        Assert.Null(exception);
    }

    [Fact]
    public void GetAutomaticPreset_ReactsToPixelDistribution()
    {
        var darkMetadata = new DicomMetadata { PixelData = Enumerable.Repeat((byte)20, 1000).ToList() };
        var brightMetadata = new DicomMetadata { PixelData = Enumerable.Repeat((byte)200, 1000).ToList() };

        var darkPreset = WindowingPresetService.GetAutomaticPreset(darkMetadata);
        var brightPreset = WindowingPresetService.GetAutomaticPreset(brightMetadata);

        Assert.NotEqual(darkPreset.Center, brightPreset.Center);
    }
}
