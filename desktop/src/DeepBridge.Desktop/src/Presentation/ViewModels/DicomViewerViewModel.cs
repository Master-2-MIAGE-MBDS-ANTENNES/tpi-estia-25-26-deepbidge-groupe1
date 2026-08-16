using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using DeepBridge.Dicom.Imaging;
using DeepBridge.Dicom.Layout;
using DeepBridge.Dicom.Models;
using DeepBridge.Dicom.Volume;
using DeepBridge.Desktop.Infrastructure.Reading;

namespace DeepBridge.Desktop.Presentation.ViewModels;

public partial class DicomViewerViewModel : ObservableObject
{
    /// <summary>Vrai tant que la série n'est pas lue : rien d'autre n'est affichable avant.</summary>
    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _loadingStatus = string.Empty;

    [ObservableProperty]
    private int _currentSlice;

    [ObservableProperty]
    private int _slicesCount;

    [ObservableProperty]
    private int _windowWidth;

    [ObservableProperty]
    private int _windowCenter;

    [ObservableProperty]
    private int _minSlice;

    [ObservableProperty]
    private int _maxSlice;

    /// <summary>Identité et examen : constants sur toute la série, lus sur la première coupe.
    /// Aucun champ inventé — ce qui manque le dit, il ne s'affiche pas vide.</summary>
    [ObservableProperty]
    private string _patientId = string.Empty;

    /// <summary>Âge et sexe ensemble : ils se lisent comme un seul trait du patient.</summary>
    [ObservableProperty]
    private string _patientProfile = string.Empty;

    [ObservableProperty]
    private string _studyDate = string.Empty;

    [ObservableProperty]
    private string _modality = string.Empty;

    /// <summary>Ce que la coupe montre, pour le repere (#40) : "Vue axiale (du dessus)" plutot
    /// que rien. Vide quand la geometrie manque.</summary>
    [ObservableProperty]
    private string _orientationLabel = string.Empty;

    /// <summary>Le plan affiche (#52). `CurrentSlice` reste l'index dans le plan acquis : les
    /// masques, l'analyse et la vue 3D continuent de parler de coupes acquises, jamais
    /// reconstruites.</summary>
    [ObservableProperty]
    private ReslicePlane _plane = ReslicePlane.Axial;

    /// <summary>Index dans le plan reconstruit courant. Sans objet tant que `Plane` vaut Axial.</summary>
    [ObservableProperty]
    private int _planeIndex;

    /// <summary>Vrai quand la serie se prete a la reconstruction : sinon les fleches ne changent
    /// pas de plan et l'interface ne propose rien qu'on ne saurait pas reconstruire honnetement.</summary>
    [ObservableProperty]
    private bool _canReslice;

    // Calcule une fois par serie (Initialize) : indique si l'indice croissant avance vers la
    // tete ou vers les pieds, pour que le repere reste tete-en-haut quel que soit le sens
    // d'acquisition. Null quand la geometrie manque sur l'une des coupes extremes.
    private bool? _indexIncreasesTowardHead;

    public DicomMetadata[] Dicoms { get; private set; } = [];

    public IReadOnlyList<WindowingOption> WindowingOptions { get; private set; } = [];

    /// <summary>
    /// Lit la série hors du thread UI. Une série cervicale fait 500 à 1400 fichiers : la lire
    /// dans le constructeur de la fenêtre gelait l'application avant même qu'elle s'affiche.
    /// </summary>
    public async Task LoadSeriesAsync(string folder, CancellationToken cancellationToken = default)
    {
        IsLoading = true;
        LoadingStatus = "Lecture de la série…";
        try
        {
            var slices = await Task.Run(() => DicomSeriesReader.ReadAllDicomFiles(folder), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            Initialize(slices);
        }
        finally
        {
            IsLoading = false;
        }
    }

    // Split from LoadSeries so tests can pass synthetic slices, no real file needed.
    public void Initialize(DicomMetadata[] dicoms)
    {
        Dicoms = dicoms;

        CurrentSlice = 0;
        SlicesCount = Dicoms.Length;
        WindowCenter = Dicoms.Length > 0 ? Dicoms[0].WindowCenter : 0;
        WindowWidth = Dicoms.Length > 0 ? Dicoms[0].WindowWidth : 0;
        MinSlice = 1;
        MaxSlice = Dicoms.Length;

        var first = Dicoms.Length > 0 ? Dicoms[0] : null;
        PatientId = Or(first?.PatientID, "Identifiant absent");
        PatientProfile = (first?.PatientAgeYears is int age ? $"{age} ans" : "âge inconnu")
                       + " · " + Sex(first?.PatientSex);
        StudyDate = first?.StudyDate?.ToString("d", CultureInfo.CurrentCulture) ?? "date inconnue";
        Modality = Or(first?.Modality, "modalité inconnue");

        _indexIncreasesTowardHead = Dicoms.Length > 1
            ? SliceLocator.IndexIncreasesTowardHead(Dicoms[0], Dicoms[^1])
            : null;
        OrientationLabel = first is null ? string.Empty : DescribePlane(SliceLocator.DeterminePlane(first));

        Plane = ReslicePlane.Axial;
        PlaneIndex = 0;
        CanReslice = MprResampler.CanReslice(Dicoms);

        var options = new List<WindowingOption> { new("--Par default", WindowingOptionKind.Default) };
        options.AddRange(WindowingPresetService.Presets.Select(p => new WindowingOption(p.Label, WindowingOptionKind.Preset, p)));
        options.Add(new WindowingOption("Automatique", WindowingOptionKind.Automatic));
        WindowingOptions = options;
    }

    private static string Or(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    // PatientSex (0010,0040) : M/F/O sont les seules valeurs du contrat, le reste est inconnu.
    private static string Sex(string? patientSex) => patientSex?.Trim().ToUpperInvariant() switch
    {
        "M" => "homme",
        "F" => "femme",
        "O" => "autre",
        _ => "sexe non renseigné",
    };

    private static string DescribePlane(AcquisitionPlane plane) => plane switch
    {
        AcquisitionPlane.Axial => "Vue axiale (du dessus)",
        AcquisitionPlane.Sagittal => "Vue sagittale (de profil)",
        AcquisitionPlane.Coronal => "Vue coronale (de face)",
        AcquisitionPlane.Oblique => "Vue oblique",
        _ => string.Empty,
    };

    /// <summary>Nombre d'images navigables dans le plan courant.</summary>
    public int PlaneSliceCount => Dicoms.Length == 0 ? 0 : MprResampler.Count(Dicoms, Plane);

    /// <summary>Ce que l'utilisateur regarde. « Reconstruit » y est dit : un plan calcule depuis
    /// des coupes axiales n'a pas la resolution d'une seconde acquisition, et le laisser croire
    /// serait un mensonge sur l'image.</summary>
    public string PlaneLabel => Plane switch
    {
        ReslicePlane.Sagittal => "Vue sagittale reconstruite",
        ReslicePlane.Coronal => "Vue coronale reconstruite",
        _ => OrientationLabel,
    };

    // L'ordre des fleches gauche/droite : le plan acquis d'abord, les reconstruits ensuite.
    private static readonly ReslicePlane[] PlaneCycle =
        [ReslicePlane.Axial, ReslicePlane.Coronal, ReslicePlane.Sagittal];

    /// <summary>Plan suivant (`direction` = +1) ou precedent. On se place au milieu du nouveau
    /// plan : l'index de celui qu'on quitte n'y designe rien.</summary>
    public void CyclePlane(int direction)
    {
        if (!CanReslice)
        {
            return;
        }

        int at = Array.IndexOf(PlaneCycle, Plane);
        int next = ((at + direction) % PlaneCycle.Length + PlaneCycle.Length) % PlaneCycle.Length;
        Plane = PlaneCycle[next];
        PlaneIndex = Plane == ReslicePlane.Axial ? CurrentSlice : PlaneSliceCount / 2;
    }

    /// <summary>Une image plus loin dans le plan courant. Haut = index croissant : dans le plan
    /// acquis il va vers la tete ou vers les pieds selon le sens d'acquisition, et dans un plan
    /// reconstruit il traverse le patient — aucun des deux n'a de haut anatomique.</summary>
    public void Advance(int delta)
    {
        if (Plane == ReslicePlane.Axial)
        {
            CurrentSlice = Math.Clamp(CurrentSlice + delta, 0, SlicesCount - 1);
            return;
        }

        PlaneIndex = Math.Clamp(PlaneIndex + delta, 0, PlaneSliceCount - 1);
    }

    /// <summary>Position de la coupe courante et de la plage analysee le long de la serie,
    /// tete en haut : donnees brutes pour le repere (#40), sans rien connaitre d'Avalonia.</summary>
    public SliceLocator.SlicePosition GetSlicePosition() =>
        SliceLocator.Compute(CurrentSlice, MinSlice, MaxSlice, SlicesCount, _indexIncreasesTowardHead);

    public void ResetSelection()
    {
        MinSlice = 1;
        MaxSlice = Dicoms.Length;
        WindowCenter = Dicoms[CurrentSlice].WindowCenter;
        WindowWidth = Dicoms[CurrentSlice].WindowWidth;
    }

    public void ApplyWindowingOption(WindowingOption option)
    {
        switch (option.Kind)
        {
            case WindowingOptionKind.Default:
                WindowWidth = Dicoms[CurrentSlice].WindowWidth;
                WindowCenter = Dicoms[CurrentSlice].WindowCenter;
                break;
            case WindowingOptionKind.Automatic:
                var automatic = WindowingPresetService.GetAutomaticPreset(Dicoms[CurrentSlice]);
                WindowWidth = automatic.Width;
                WindowCenter = automatic.Center;
                break;
            case WindowingOptionKind.Preset:
                if (option.Preset is not null)
                {
                    WindowWidth = option.Preset.Width;
                    WindowCenter = option.Preset.Center;
                }
                break;
        }
    }

    public void ApplyNeckDetectionResult(NeckDetectionResult result)
    {
        CurrentSlice = result.BestSlice;
        MinSlice = result.NeckTop;
        MaxSlice = result.NeckBottom;
    }
}
