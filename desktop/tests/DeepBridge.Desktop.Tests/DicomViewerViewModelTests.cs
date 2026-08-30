using DeepBridge.Dicom.Models;
using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Tests;

public class DicomViewerViewModelTests
{
    private static DicomMetadata Slice(int windowWidth = 100, int windowCenter = 50) =>
        new() { WindowWidth = windowWidth, WindowCenter = windowCenter, PixelData = [] };

    private static DicomViewerViewModel CreateInitialized(int sliceCount = 3)
    {
        var vm = new DicomViewerViewModel();
        vm.Initialize(Enumerable.Range(0, sliceCount).Select(_ => Slice()).ToArray());
        return vm;
    }

    // Every windowing property redraws when it changes, so a slice with no pixel grid used to
    // throw out of the setter that reached it, mid-Initialize.
    [Fact]
    public void SlicesWithoutAPixelGrid_LeaveNoImageInsteadOfThrowing()
    {
        var vm = CreateInitialized(sliceCount: 3);

        Assert.Null(vm.SliceImage);

        vm.WindowCenter = 900;
        vm.CurrentSlice = 2;

        Assert.Null(vm.SliceImage);
        Assert.Equal(2, vm.CurrentSlice);
    }

    [Fact]
    public void Title_TracksLoadingThenThePatient()
    {
        var vm = new DicomViewerViewModel { IsLoading = true };

        Assert.Equal("Lecture de la série…", vm.Title);

        vm.IsLoading = false;
        vm.PatientId = "CT_42";
        vm.StudyDate = "01/02/2026";

        Assert.Equal("CT_42 · 01/02/2026", vm.Title);
    }

    [Fact]
    public void Initialize_SeedsRangeFromFirstSlice()
    {
        var vm = CreateInitialized(sliceCount: 5);

        Assert.Equal(5, vm.SlicesCount);
        Assert.Equal(1, vm.MinSlice);
        Assert.Equal(5, vm.MaxSlice);
    }

    // Every series opened here is cervical: defaulting to the file's own (usually soft-tissue)
    // windowing made the user hunt for this same preset in a dropdown on every single study.
    [Fact]
    public void Initialize_AutoSelectsTheCarotidPreset()
    {
        var vm = CreateInitialized();
        var carotidPreset = DeepBridge.Dicom.Imaging.WindowingPresetService.Presets
            .Single(p => p.Label == DeepBridge.Dicom.Imaging.WindowingPresetService.CarotidPresetLabel);

        Assert.Equal(carotidPreset.Label, vm.SelectedWindowingOption?.Label);
        Assert.Equal(carotidPreset.Width, vm.WindowWidth);
        Assert.Equal(carotidPreset.Center, vm.WindowCenter);
    }

    [Fact]
    public void Initialize_ReadsThePatientBlockFromTheFirstSlice()
    {
        var vm = new DicomViewerViewModel();
        vm.Initialize(
        [
            new DicomMetadata
            {
                PatientID = "ANON-0042",
                PatientAgeYears = 72,
                PatientSex = "F",
                Modality = "CT",
                StudyDate = new DateTime(2024, 3, 12),
                PixelData = [],
            },
        ]);

        Assert.Equal("ANON-0042", vm.PatientId);
        Assert.Contains("72 ans", vm.PatientProfile);
        Assert.Contains("femme", vm.PatientProfile);
        Assert.Contains("2024", vm.StudyDate);
        Assert.Equal("CT", vm.Modality);
        Assert.Equal(1, vm.SlicesCount);
    }

    [Fact]
    public void Initialize_MissingPatientFields_SayItRatherThanShowingBlanks()
    {
        var vm = CreateInitialized();

        Assert.Equal("Identifiant absent", vm.PatientId);
        Assert.Contains("âge inconnu", vm.PatientProfile);
        Assert.Contains("sexe non renseigné", vm.PatientProfile);
        Assert.Equal("date inconnue", vm.StudyDate);
        Assert.Equal("modalité inconnue", vm.Modality);
    }

    [Fact]
    public void Initialize_BuildsWindowingOptions_WithDefaultAndAutomaticAndAllPresets()
    {
        var vm = CreateInitialized();

        Assert.Contains(vm.WindowingOptions, o => o.Kind == WindowingOptionKind.Default);
        Assert.Contains(vm.WindowingOptions, o => o.Kind == WindowingOptionKind.Automatic);
        Assert.Contains(vm.WindowingOptions, o => o.Kind == WindowingOptionKind.Preset && o.Label == "Cerveau");
    }

    [Fact]
    public void ApplyWindowingOption_Default_RestoresCurrentSliceOwnValues()
    {
        var vm = CreateInitialized();
        vm.WindowWidth = 999;
        vm.WindowCenter = 999;

        vm.ApplyWindowingOption(new WindowingOption("--Par default", WindowingOptionKind.Default));

        Assert.Equal(100, vm.WindowWidth);
        Assert.Equal(50, vm.WindowCenter);
    }

    [Fact]
    public void ApplyWindowingOption_Preset_UsesThePresetValues()
    {
        var vm = CreateInitialized();
        var preset = new DeepBridge.Dicom.Models.WindowingPreset("Cerveau", 80, 40);

        vm.ApplyWindowingOption(new WindowingOption("Cerveau", WindowingOptionKind.Preset, preset));

        Assert.Equal(80, vm.WindowWidth);
        Assert.Equal(40, vm.WindowCenter);
    }

    [Fact]
    public void ApplyNeckDetectionResult_UpdatesCurrentAndRange()
    {
        var vm = CreateInitialized(sliceCount: 10);

        vm.ApplyNeckDetectionResult(new NeckDetectionResult { BestSlice = 4, NeckTop = 2, NeckBottom = 7 });

        Assert.Equal(4, vm.CurrentSlice);
        Assert.Equal(3, vm.MinSlice);
        Assert.Equal(8, vm.MaxSlice);
    }

    [Fact]
    public void DefineCutLine_EnablesDrawingImmediatelyWithoutBuildingTheVolume()
    {
        var vm = CreateInitialized(sliceCount: 10);

        vm.DefineCutLineCommand.Execute(null);

        Assert.True(vm.IsDrawingCutLine);
        Assert.Null(vm.Volume.PointCloud);
    }

    [Fact]
    public void ResetSelection_RestoresFullRangeAndCurrentSliceWindowing()
    {
        var vm = CreateInitialized(sliceCount: 10);
        vm.MinSlice = 3;
        vm.MaxSlice = 6;
        vm.WindowWidth = 1;
        vm.WindowCenter = 1;

        vm.ResetSelectionCommand.Execute(null);

        Assert.Equal(1, vm.MinSlice);
        Assert.Equal(10, vm.MaxSlice);
        Assert.Equal(100, vm.WindowWidth);
        Assert.Equal(50, vm.WindowCenter);
    }
}
