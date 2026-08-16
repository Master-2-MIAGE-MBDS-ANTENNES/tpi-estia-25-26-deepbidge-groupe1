using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using DeepBridge.Dicom.Neck;
using DeepBridge.Dicom.Volume;
using DeepBridge.Desktop.Infrastructure.Rendering;
using DeepBridge.Desktop.Infrastructure.Api;
using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Presentation.Views;

public partial class DicomViewer : Window
{
    private readonly string _folder = string.Empty;

    private StenosisAnalysisViewModel? _analysis;

    /// <summary>Couvre toute la vie de la fenêtre : lecture de la série puis analyse.</summary>
    private CancellationTokenSource? _work;

    // Parameterless constructor required by the Avalonia XAML loader.
    public DicomViewer()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, Viewer_KeyDown, RoutingStrategies.Tunnel);
    }

    public DicomViewer(string folder) : this()
    {
        _folder = folder;
        var ctx = new DicomViewerViewModel();

        // Les coupes partent vers l'API telles qu'elles sont affichées : même fenêtrage.
        _analysis = new StenosisAnalysisViewModel(
            StenosisApi.Create(),
            slice => AvaloniaBitmapConverter.EncodePng(slice, ctx.WindowWidth, ctx.WindowCenter));

        // Le bloc « carotides » se lie à l'analyse, le reste de la fenêtre à la série. Posé
        // avant celui de la fenêtre, sinon le panneau hérite une seconde du mauvais type et
        // chaque binding compilé du bloc journalise une erreur.
        AnalysisPanel.DataContext = _analysis;
        DataContext = ctx;
    }

    // Rien de lourd n'est fait avant que la fenêtre soit à l'écran : ni la lecture de la série,
    // ni l'analyse. Le constructeur ne fait plus que câbler (#36).
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _ = OpenStudyAsync();
    }

    // Fermer l'étude annule ce qui tourne : sans ça la lecture et l'analyse continueraient sur
    // une fenêtre morte, et ouvrir une autre étude laisserait deux inférences en concurrence.
    protected override void OnClosed(EventArgs e)
    {
        _work?.Cancel();
        base.OnClosed(e);
    }

    /// <summary>
    /// Lire la série, l'afficher, puis analyser — le tout hors du thread UI. Une série cervicale
    /// fait 500 à 1400 fichiers : les lire dans le constructeur gelait l'application avant même
    /// qu'elle s'affiche.
    /// </summary>
    private async Task OpenStudyAsync()
    {
        if (DataContext is not DicomViewerViewModel ctx)
        {
            return;
        }

        _work?.Cancel();
        _work = new CancellationTokenSource();
        var cancellationToken = _work.Token;

        try
        {
            await ctx.LoadSeriesAsync(_folder, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            // Un dossier illisible laisse la fenêtre ouverte en le disant, il ne la fait pas tomber.
            ctx.LoadingStatus = $"Série illisible : {exception.Message}";
            ctx.IsLoading = true;
            return;
        }

        if (ctx.Dicoms.Length == 0)
        {
            ctx.LoadingStatus = "Aucune coupe lisible dans ce dossier.";
            ctx.IsLoading = true;
            return;
        }

        WindowOptimisationComboBox.ItemsSource = ctx.WindowingOptions;

        MinSlice.Minimum = 1;
        MinSlice.Maximum = ctx.Dicoms.Length;
        MaxSlice.Minimum = 1;
        MaxSlice.Maximum = ctx.Dicoms.Length;

        ChangeSlice(ctx.CurrentSlice);

        await RunAnalysisAsync(cancellationToken);
    }

    /// <summary>
    /// La chaîne complète, sans qu'aucune de ses étapes ne soit nommée dans l'interface :
    /// région cervicale → segmentation → mesures. Relançable telle quelle après correction
    /// manuelle de la plage.
    /// </summary>
    /// <param name="userAsked">
    /// `true` quand l'utilisateur a explicitement demandé l'envoi : seul cas où des coupes
    /// peuvent partir vers un service non local.
    /// </param>
    private async Task RunAnalysisAsync(CancellationToken cancellationToken, bool userAsked = false)
    {
        if (DataContext is not DicomViewerViewModel ctx || _analysis is null || ctx.Dicoms.Length == 0)
        {
            return;
        }

        if (!userAsked && !StenosisApi.IsLoopback)
        {
            // docs/COMPLIANCE.md §4 : envoyer des coupes sans acte explicite n'est acceptable
            // que tant que le service reste sur cette machine.
            _analysis.Status = $"Le service ({StenosisApi.BaseUrl}) n'est pas sur cette machine : "
                             + "l'envoi des coupes demande votre accord.";
            _analysis.CanRetry = true;
            return;
        }

        try
        {
            _analysis.Status = "Localisation de la région cervicale…";
            int windowWidth = ctx.WindowWidth;
            int windowCenter = ctx.WindowCenter;

            // Hors du thread UI : la détection lit les pixels de la moitié de la série, et
            // l'exigence de #36 est que le curseur de coupes réponde pendant ce temps.
            var neck = await Task.Run(
                () => NeckDetectionService.DetectNeckAsync(
                    ctx.Dicoms, windowWidth, windowCenter, cancellationToken: cancellationToken),
                cancellationToken);

            ctx.ApplyNeckDetectionResult(neck);
            ChangeSlice(ctx.CurrentSlice);

            _analysis.Symptomatic = SymptomaticCheck.IsChecked;
            await _analysis.AnalyzeAsync(ctx.Dicoms, ctx.MinSlice, ctx.MaxSlice, cancellationToken);
            UpdateMaskOverlay(ctx.CurrentSlice);
        }
        catch (OperationCanceledException)
        {
            // Fenêtre fermée ou nouvelle passe demandée : il n'y a rien à dire à l'utilisateur.
        }
        catch (Exception exception)
        {
            // Une analyse que personne n'a déclenchée ne doit pas échouer en silence.
            _analysis.Status = $"Échec de l'analyse : {exception.Message}";
            _analysis.CanRetry = true;
        }
    }

    private void ChangeSlice(int index)
    {
        if (DataContext is not DicomViewerViewModel ctx)
        {
            return;
        }

        ctx.CurrentSlice = index;
        Refresh();
    }

    /// <summary>
    /// Tout ce que la fenêtre montre du plan courant : l'image, le curseur, le fenêtrage, le
    /// masque et le repère. Séparé de `ChangeSlice` depuis #52 : changer de plan repeint la
    /// même chose sans changer de coupe acquise.
    /// </summary>
    private void Refresh()
    {
        if (DataContext is not DicomViewerViewModel ctx || ctx.Dicoms.Length == 0)
        {
            return;
        }

        bool reconstructed = ctx.Plane != ReslicePlane.Axial;
        if (reconstructed)
        {
            var reslice = MprResampler.Build(
                ctx.Dicoms, ctx.Plane, ctx.PlaneIndex, ctx.WindowWidth, ctx.WindowCenter);
            SliceRepresentation.Source = AvaloniaBitmapConverter.FromReslice(reslice);
            SliceInformation.Text = $"{ctx.PlaneLabel} — {ctx.PlaneIndex + 1} / {ctx.PlaneSliceCount}";
            SliceSlider.Minimum = 0;
            SliceSlider.Maximum = Math.Max(0, ctx.PlaneSliceCount - 1);
            SliceSlider.Value = ctx.PlaneIndex;
        }
        else
        {
            SliceRepresentation.Source = AvaloniaBitmapConverter.ConvertToAvaloniaBitmap(
                ctx.Dicoms[ctx.CurrentSlice], ctx.WindowWidth, ctx.WindowCenter);
            SliceInformation.Text = $"Slice {ctx.CurrentSlice} of {ctx.SlicesCount - 1}";
            SliceSlider.Minimum = 1;
            SliceSlider.Maximum = ctx.SlicesCount - 1;
            SliceSlider.Value = ctx.CurrentSlice;
        }

        ReconstructedPlaneHint.IsVisible = reconstructed;

        MinSlice.Value = ctx.MinSlice;
        MaxSlice.Value = ctx.MaxSlice;
        RangeHint.Text = $"{ctx.MaxSlice - ctx.MinSlice + 1} coupes sur {ctx.SlicesCount}";

        WindowCenterSliderLabel.Text = $"Window Center : {ctx.WindowCenter}";
        WindowCenterSlider.Value = ctx.WindowCenter;

        WindowWidthSliderLabel.Text = $"Window Width : {ctx.WindowWidth}";
        WindowWidthSlider.Value = ctx.WindowWidth;

        UpdateMaskOverlay(ctx.CurrentSlice);
        UpdateSliceLocator(ctx);
    }

    // Hauteur en pixels du canevas du repère (#40) : doit rester alignée sur le Height="140"
    // fixé dans DicomViewer.axaml -- lu depuis le XAML plutôt que Bounds.Height, qui vaut 0
    // avant la première passe de layout.
    private const double SliceLocatorHeight = 140;

    private void UpdateSliceLocator(DicomViewerViewModel ctx)
    {
        // Dans un plan reconstruit, toute la hauteur du patient est déjà dans l'image : une jauge
        // de position le long de l'axe tête-pieds n'y désigne rien.
        if (ctx.SlicesCount <= 1 || ctx.Plane != ReslicePlane.Axial)
        {
            SliceLocatorWidget.IsVisible = false;
            return;
        }

        SliceLocatorWidget.IsVisible = true;
        SliceLocatorOrientationLabel.Text = ctx.OrientationLabel;

        var position = ctx.GetSlicePosition();

        double bandTop = position.RangeStartFromHead * SliceLocatorHeight;
        double bandBottom = position.RangeEndFromHead * SliceLocatorHeight;
        Canvas.SetTop(SliceLocatorRangeBand, bandTop);
        SliceLocatorRangeBand.Height = Math.Max(1, bandBottom - bandTop);

        const double markerHeight = 3;
        double markerTop = Math.Clamp(
            (position.MarkerFromHead * SliceLocatorHeight) - (markerHeight / 2),
            0,
            SliceLocatorHeight - markerHeight);
        Canvas.SetTop(SliceLocatorMarker, markerTop);
    }

    // Le masque n'existe que pour les coupes envoyées à l'API : ailleurs, rien à superposer.
    // Une coupe hors plage analysée le dit, plutôt que de laisser croire à une absence de carotide.
    private void UpdateMaskOverlay(int index)
    {
        // Les masques viennent des coupes acquises : les superposer à un plan reconstruit
        // laisserait croire à une segmentation qui n'a jamais été faite dans ce plan.
        if (DataContext is DicomViewerViewModel ctx && ctx.Plane != ReslicePlane.Axial)
        {
            MaskOverlay.Source = null;
            MaskOverlay.IsVisible = false;
            OutOfRangeHint.IsVisible = false;
            return;
        }

        var mask = _analysis?.MaskForSlice(index);
        if (mask is null)
        {
            MaskOverlay.Source = null;
            MaskOverlay.IsVisible = false;
            OutOfRangeHint.IsVisible = _analysis?.HasResult == true;
            return;
        }

        try
        {
            MaskOverlay.Source = AvaloniaBitmapConverter.DecodeMaskAsRedOutline(mask);
            MaskOverlay.IsVisible = true;
        }
        catch (Exception exception)
        {
            // Ce chemin est appelé à chaque déplacement du curseur : un masque indécodable
            // faisait tomber l'application entière au milieu d'un examen. Il retire le calque
            // et le dit — les mesures du panneau, elles, restent valides.
            MaskOverlay.Source = null;
            MaskOverlay.IsVisible = false;
            if (_analysis is not null)
            {
                _analysis.Status = $"Masque non affichable : {exception.Message}";
            }
        }

        OutOfRangeHint.IsVisible = false;
    }

    #region Events

    private void ResetSelection_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is DicomViewerViewModel ctx)
        {
            ctx.ResetSelection();
            // Sinon la liste continue d'afficher le préréglage qui vient d'être annulé.
            WindowOptimisationComboBox.SelectedItem = null;
            ChangeSlice(ctx.CurrentSlice);
        }
    }

    // Les deux bornes n'étaient reliées à rien : les modifier n'avait aucun effet sur la plage
    // réellement envoyée à l'analyse et à la vue 3D.
    private void SliceRange_ValueChanged(object? sender, NumericUpDownValueChangedEventArgs e)
    {
        if (DataContext is not DicomViewerViewModel ctx || ctx.Dicoms.Length == 0)
        {
            return;
        }

        int min = (int)(MinSlice.Value ?? 1);
        int max = (int)(MaxSlice.Value ?? ctx.Dicoms.Length);
        if (min == ctx.MinSlice && max == ctx.MaxSlice)
        {
            return; // Écho de ChangeSlice qui vient d'écrire les bornes : pas de boucle.
        }

        ctx.MinSlice = Math.Clamp(min, 1, ctx.Dicoms.Length);
        ctx.MaxSlice = Math.Clamp(max, ctx.MinSlice, ctx.Dicoms.Length);
        ChangeSlice(ctx.CurrentSlice);
    }

    // N'apparaît qu'après un échec, ou quand le service n'est pas local et attend un accord.
    // Le chemin normal n'a pas de bouton : il n'y aurait rien à décider en l'appuyant.
    private async void Retry_Click(object? sender, RoutedEventArgs e)
    {
        _work?.Cancel();
        _work = new CancellationTokenSource();
        await RunAnalysisAsync(_work.Token, userAsked: true);
    }

    private async void Render3D_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not DicomViewerViewModel ctx || ctx.Dicoms.Length == 0)
        {
            return;
        }

        // Use the current slice range, narrowed to the neck if it was located.
        int minSlice = Math.Max(0, ctx.MinSlice - 1);
        int maxSlice = Math.Min(ctx.Dicoms.Length - 1, ctx.MaxSlice - 1);

        var window = new Volume3DWindow(ctx.Dicoms, minSlice, maxSlice);
        await window.ShowDialog<bool>(this);
    }

    private void SliceSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (DataContext is not DicomViewerViewModel ctx || ctx.Dicoms.Length == 0)
        {
            return;
        }

        int value = (int)e.NewValue;
        if (ctx.Plane == ReslicePlane.Axial)
        {
            ChangeSlice(value);
            return;
        }

        if (value == ctx.PlaneIndex)
        {
            return; // Écho de Refresh qui vient d'écrire le curseur : pas de boucle.
        }

        ctx.PlaneIndex = value;
        Refresh();
    }

    /// <summary>
    /// Les flèches (#52) : gauche/droite changent de plan, haut/bas parcourent le plan courant.
    /// </summary>
    /// <remarks>
    /// Posé en tunnel dans le constructeur : un curseur qui a le focus consomme les flèches avant
    /// que la fenêtre les voie.
    /// </remarks>
    private void Viewer_KeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not DicomViewerViewModel ctx || ctx.Dicoms.Length == 0)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Left when ctx.CanReslice:
                ctx.CyclePlane(-1);
                break;
            case Key.Right when ctx.CanReslice:
                ctx.CyclePlane(1);
                break;
            case Key.Up:
                ctx.Advance(1);
                break;
            case Key.Down:
                ctx.Advance(-1);
                break;
            default:
                return;
        }

        e.Handled = true;
        Refresh();
    }

    private void WindowCenterSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (DataContext is DicomViewerViewModel ctx)
        {
            ctx.WindowCenter = (int)e.NewValue;
            ChangeSlice(ctx.CurrentSlice);
        }
    }

    private void WindowWidthSlider_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (DataContext is DicomViewerViewModel ctx)
        {
            ctx.WindowWidth = (int)e.NewValue;
            ChangeSlice(ctx.CurrentSlice);
        }
    }

    private void WindowOptimisationComboBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox combo || DataContext is not DicomViewerViewModel ctx)
        {
            return;
        }

        if (combo.SelectedItem is WindowingOption option)
        {
            ctx.ApplyWindowingOption(option);
            ChangeSlice(ctx.CurrentSlice);
        }
    }
    #endregion
}
