using DeepBridge.Dicom.Models;

namespace DeepBridge.Dicom.Imaging;

public class WindowingPresetService
{
    /// <summary>The preset the study view selects automatically on a cervical series: named so
    /// the auto-select code and this table can't drift apart into two different strings.</summary>
    public const string CarotidPresetLabel = "Angiographie (Carotides)";

    public static WindowingPreset[] Presets
    {
        get
        {
            return new WindowingPreset[]
            {
                // Carotid-specific preset
                new WindowingPreset(CarotidPresetLabel, 300, 120),

                // Per-tissue presets
                new WindowingPreset("Tissus mous du cou", 350, 70),
                new WindowingPreset("Cerveau", 80, 40),
                new WindowingPreset("Poumon", 1500, -600),
                new WindowingPreset("Os", 2500, 480),
                new WindowingPreset("Contraste standard", 400, 50)
            };
        }
    }

    public static WindowingPreset? GetPresetByLabel(string label)
    {
        return Presets.FirstOrDefault(p => p.Label.Equals(label, StringComparison.OrdinalIgnoreCase));
    }

    public static WindowingPreset GetAutomaticPreset(DicomMetadata metadata)
    {
        int maxHU = 4095;
        int[] histogram = new int[maxHU + 1];
        int totalPixels = 0;

        int minValue = maxHU;
        int maxValue = 0;

        // Build histogram
        for (int i = 0; i < metadata.PixelData.Count; i++)
        {
            int intensity = metadata.PixelData[i];

            if (intensity == 0)
            {
                continue; // skip black
            }

            if (intensity > maxHU)
            {
                intensity = maxHU;
            }

            histogram[intensity]++;
            totalPixels++;

            if (intensity < minValue)
            {
                minValue = intensity;
            }

            if (intensity > maxValue)
            {
                maxValue = intensity;
            }
        }

        // 5th and 95th percentiles
        int minPixelCount = (int)(totalPixels * 0.05);
        int maxPixelCount = (int)(totalPixels * 0.95);
        int pixelSum = 0;

        int effectiveMin = 0;
        int effectiveMax = maxHU;

        for (int i = 0; i <= maxHU; i++)
        {
            pixelSum += histogram[i];

            if (pixelSum >= minPixelCount && effectiveMin == 0)
            {
                effectiveMin = i;
            }

            if (pixelSum >= maxPixelCount)
            {
                effectiveMax = i;
                break;
            }
        }

        int windowWidth = effectiveMax - effectiveMin;
        int windowCenter = effectiveMin + windowWidth / 2;

        // Clamp to sane bounds
        windowWidth = Math.Max(50, Math.Min(4000, windowWidth));
        windowCenter = Math.Max(0, Math.Min(4000, windowCenter));

        return new WindowingPreset("Automatique", windowWidth, windowCenter);
    }
}
