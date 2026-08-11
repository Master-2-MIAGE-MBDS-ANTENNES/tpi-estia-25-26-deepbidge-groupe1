using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using DeepBridge.Dicom.Neck;
using DeepBridge.Desktop.Infrastructure.Rendering;
using DeepBridge.Desktop.Infrastructure.Api;
using DeepBridge.Desktop.Presentation.ViewModels;

namespace DeepBridge.Desktop.Presentation.Views;

public partial class DicomViewer : Window
{
    private StenosisAnalysisViewModel? _analysis;

    private CancellationTokenSource? _analysisCancellation;

    // Parameterless constructor required by the Avalonia XAML loader.
    public DicomViewer()
    {
        InitializeComponent();
    }

    public DicomViewer(string folder) : this()
    {
        var ctx = new DicomViewerViewModel();
        ctx.LoadSeries(folder);

        // Les coupes partent vers l'API telles qu'elles sont affichées : même fenêtrage.
        _analysis = new StenosisAnalysisViewModel(
            StenosisApi.Create(),
            slice => AvaloniaBitmapConverter.EncodePng(slice, ctx.WindowWidth, ctx.WindowCenter));

        // Le bloc « carotides » se lie à l'analyse, le reste de la fenêtre à la série. Posé
        // avant celui de la fenêtre, sinon le panneau hérite une seconde du mauvais type et
        // chaque binding compilé du bloc journalise une erreur.
        AnalysisPanel.DataContext = _analysis;
        DataContext = ctx;

        WindowOptimisationComboBox.ItemsSource = ctx.WindowingOptions;

        MinSlice.Minimum = 1;
        MinSlice.Maximum = ctx.Dicoms.Length;
        MaxSlice.Minimum = 1;
        MaxSlice.Maximum = ctx.Dicoms.Length;

        ChangeSlice(ctx.CurrentSlice);
    }

    // L'étude s'ouvre sur sa coupe ; l'analyse court derrière sans qu'on l'ait demandée (#36).
    // Depuis OnOpened et non du constructeur : la fenêtre est affichée avant que le travail parte.
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        _ = RunAnalysisAsync();
    }

    // Fermer l'étude annule ce qui tourne : sans ça l'analyse continuerait sur une fenêtre morte,
    // et ouvrir une autre étude laisserait deux inférences en concurrence.
    protected override void OnClosed(EventArgs e)
    {
        _analysisCancellation?.Cancel();
        base.OnClosed(e);
    }

    /// <summary>
    /// La chaîne complète, sans qu'aucune de ses étapes ne soit nommée dans l'interface :
    /// région cervicale → segmentation → mesures. Relançable telle quelle après correction
    /// manuelle de la plage.
    /// </summary>
    /// <param name="useCurrentRange">
    /// `true` pour rejouer sur la plage affichée, `false` pour la faire redécouvrir.
    /// </param>
    private async Task RunAnalysisAsync(bool useCurrentRange = false)
    {
        if (DataContext is not DicomViewerViewModel ctx || _analysis is null || ctx.Dicoms.Length == 0)
        {
            return;
        }

        if (!useCurrentRange && !StenosisApi.IsLoopback)
        {
            // docs/COMPLIANCE.md §4 : envoyer des coupes sans acte explicite n'est acceptable
            // que tant que le service reste sur cette machine.
            _analysis.Status = $"Analyse automatique désactivée : le service ({StenosisApi.BaseUrl}) "
                             + "n'est pas local. Utilisez « Relancer l'analyse » pour l'envoyer.";
            return;
        }

        _analysisCancellation?.Cancel();
        _analysisCancellation = new CancellationTokenSource();
        var cancellationToken = _analysisCancellation.Token;

        AnalyzeButton.IsEnabled = false;
        try
        {
            if (!useCurrentRange)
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
            }

            _analysis.Symptomatic = SymptomaticCheck.IsChecked;
            await _analysis.AnalyzeAsync(ctx.Dicoms, ctx.MinSlice, ctx.MaxSlice, cancellationToken);
            UpdateMaskOverlay(ctx.CurrentSlice);
        }
        catch (OperationCanceledException)
        {
            // Fenêtre fermée ou relance demandée : il n'y a rien à dire à l'utilisateur.
        }
        catch (Exception exception)
        {
            // Une analyse que personne n'a déclenchée ne doit pas échouer en silence.
            _analysis.Status = $"Échec de l'analyse : {exception.Message}. Corrigez la plage "
                             + "si besoin, puis relancez.";
        }
        finally
        {
            AnalyzeButton.IsEnabled = true;
        }
    }

    private void ChangeSlice(int index)
    {
        if (DataContext is not DicomViewerViewModel ctx)
        {
            return;
        }

        ctx.CurrentSlice = index;
        var currentSlice = ctx.Dicoms[index];

        SliceRepresentation.Source = AvaloniaBitmapConverter.ConvertToAvaloniaBitmap(currentSlice, ctx.WindowWidth, ctx.WindowCenter);

        SliceInformation.Text = $"Slice {index} of {ctx.SlicesCount - 1}";
        SliceSlider.Minimum = 1;
        SliceSlider.Maximum = ctx.SlicesCount - 1;
        SliceSlider.Value = index;

        MinSlice.Value = ctx.MinSlice;
        MaxSlice.Value = ctx.MaxSlice;
        RangeHint.Text = $"{ctx.MaxSlice - ctx.MinSlice + 1} coupes sur {ctx.SlicesCount}";

        WindowCenterSliderLabel.Text = $"Window Center : {ctx.WindowCenter}";
        WindowCenterSlider.Value = ctx.WindowCenter;

        WindowWidthSliderLabel.Text = $"Window Width : {ctx.WindowWidth}";
        WindowWidthSlider.Value = ctx.WindowWidth;

        UpdateMaskOverlay(index);
    }

    // Le masque n'existe que pour les coupes envoyées à l'API : ailleurs, rien à superposer.
    // Une coupe hors plage analysée le dit, plutôt que de laisser croire à une absence de carotide.
    private void UpdateMaskOverlay(int index)
    {
        var mask = _analysis?.MaskForSlice(index);
        MaskOverlay.Source = mask is null ? null : AvaloniaBitmapConverter.DecodeMaskAsRedOutline(mask);
        MaskOverlay.IsVisible = mask is not null;
        OutOfRangeHint.IsVisible = _analysis?.HasResult == true && mask is null;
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

    // Chemin de correction, pas le chemin normal : rejoue sur la plage affichée après que
    // l'utilisateur l'a rectifiée à la main. Le chemin normal n'a plus de bouton.
    private async void RelaunchAnalysis_Click(object? sender, RoutedEventArgs e)
        => await RunAnalysisAsync(useCurrentRange: true);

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
        double newValue = e.NewValue;
        ChangeSlice((int)newValue);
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
