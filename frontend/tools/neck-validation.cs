#:project ../src/DeepBridge.Dicom.Domain/DeepBridge.Dicom.Domain.csproj
#:project ../src/DeepBridge.Dicom.Infrastructure/DeepBridge.Dicom.Infrastructure.csproj
// Calibration harness for the neck-detection heuristic (objective O1).
// Runs against the CHU Nice dataset, which never enters Git — hence a file-based
// app kept out of the solution rather than a test.
//
//   dotnet run frontend/tools/neck-validation.cs -- survey  <scan-root>
//   dotnet run frontend/tools/neck-validation.cs -- profile <scan-root> <out-dir> [sample] [skip]
//   dotnet run frontend/tools/neck-validation.cs -- sweep   <out-dir> <annotations.csv>
//
// profile reads every slice once and caches what calibration needs: a 256-bin
// histogram of the windowed slice (any air threshold is a prefix sum of it) plus a
// coronal MIP to annotate the ground truth on. sweep then replays those curves
// through the real NeckDetectionService.SelectNeckRange.
using System.Globalization;
using System.IO.Compression;
using DeepBridge.Dicom.Domain.Imaging;
using DeepBridge.Dicom.Domain.Models;
using DeepBridge.Dicom.Domain.Neck;
using DeepBridge.Dicom.Infrastructure.Reading;
using EvilDICOM.Core;
using EvilDICOM.Core.Helpers;

const int MinSlicesPerSeries = 40;

// Wide window for the coronal MIP only. The slice's own window saturates a maximum
// projection to solid white; this one keeps skull, mandible and shoulders separable,
// which is what the range is annotated against.
const int MipWindowWidth = 2000;
const int MipWindowCenter = 300;

// Annotation contact sheets: one row of studies per image, halved resolution.
// 150 full-size coronals is more images than an annotator (human or not) will open.
const int StudiesPerSheet = 6;
const int SheetDownscale = 2;

if (args.Length < 2)
{
    Console.Error.WriteLine("usage: neck-validation.cs <survey|profile|sweep> <args...>");
    return 1;
}

switch (args[0])
{
    case "survey":
        Survey(args[1]);
        return 0;
    case "profile" when args.Length >= 3:
        Profile(
            args[1],
            args[2],
            args.Length >= 4 ? int.Parse(args[3], CultureInfo.InvariantCulture) : 0,
            args.Length >= 5 ? int.Parse(args[4], CultureInfo.InvariantCulture) : 0);
        return 0;
    case "sweep" when args.Length >= 3:
        Sweep(args[1], args[2]);
        return 0;
    default:
        Console.Error.WriteLine($"bad arguments for mode '{args[0]}'");
        return 1;
}

static void Survey(string root)
{
    Console.WriteLine("series;slices;modality;rows;columns;sliceThicknessMm;pixelSpacing;seriesDescription");

    foreach (var dir in SeriesDirectories(root))
    {
        var files = Directory.GetFiles(dir, "*.dcm");
        if (files.Length < MinSlicesPerSeries)
        {
            continue;
        }

        try
        {
            var dicom = DICOMObject.Read(files[0]);
            var meta = DicomMetadataMapper.FromDicomObject(dicom);
            var spacing = dicom.FindFirst(TagHelper.PixelSpacing)?.DData_;
            string spacingText = spacing is System.Collections.IList list && list.Count >= 2
                ? $"{Fmt(Convert.ToDouble(list[0]))}x{Fmt(Convert.ToDouble(list[1]))}"
                : "?";

            Console.WriteLine(string.Join(';', [
                Path.GetRelativePath(root, dir),
                files.Length.ToString(CultureInfo.InvariantCulture),
                meta.Modality,
                meta.Rows.ToString(CultureInfo.InvariantCulture),
                meta.Columns.ToString(CultureInfo.InvariantCulture),
                Fmt(meta.SliceThickness),
                spacingText,
                Description(dicom),
            ]));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"skip {Path.GetRelativePath(root, dir)}: {ex.GetType().Name} {ex.Message}");
        }
    }
}

// One pass over the pixels of every carotid series: histograms to a CSV, coronal MIP to a PNG.
static void Profile(string root, string outDir, int sampleSize, int sampleSkip)
{
    Directory.CreateDirectory(outDir);

    var candidates = CarotidSeries(root);
    if (sampleSize > 0)
    {
        // Fixed seed: the sample is a documented subset, reproducible by anyone re-running
        // this. Skipping N takes a set disjoint from the first N — the held-out test set.
        var random = new Random(42);
        candidates = [.. candidates.OrderBy(_ => random.Next()).Skip(sampleSkip).Take(sampleSize).OrderBy(d => d)];
    }

    Console.Error.WriteLine($"{candidates.Count} series to profile");

    var sheet = new List<(string StudyId, byte[][] Rows, int Width, int Slices)>();
    int sheetNumber = 0;
    using var index = new StreamWriter(Path.Combine(outDir, "sheets.csv"));
    index.WriteLine("sheet;position;study;slices");

    foreach (var dir in candidates)
    {
        var files = Directory.GetFiles(dir, "*.dcm");
        string studyId = StudyId(root, dir);
        try
        {
            Console.Error.WriteLine($"profiling {studyId} ({files.Length} slices)...");
            var slices = new List<(double Z, int[] Histogram, byte[] MipRow)>(files.Length);
            int columns = 0;

            foreach (var file in files)
            {
                var meta = DicomMetadataMapper.FromDicomObject(DICOMObject.Read(file));
                // Window left to the slice's own values: that is what the viewer shows
                // when the series is opened, before any preset is picked.
                var gray = DicomWindowRenderer.ConvertToGrayscaleBytes(meta);
                var mipGray = DicomWindowRenderer.ConvertToGrayscaleBytes(meta, MipWindowWidth, MipWindowCenter);
                columns = meta.Columns;

                var histogram = new int[256];
                var mipRow = new byte[meta.Columns];
                for (int y = 0; y < meta.Rows; y++)
                {
                    int offset = y * meta.Columns;
                    for (int x = 0; x < meta.Columns; x++)
                    {
                        histogram[gray[offset + x]]++;
                        if (mipGray[offset + x] > mipRow[x])
                        {
                            mipRow[x] = mipGray[offset + x];
                        }
                    }
                }

                slices.Add((meta.SliceLocation, histogram, mipRow));
            }

            // Same ordering as DicomSeriesReader.OrderAsValidatedSeries: physical position.
            var ordered = slices.OrderBy(s => s.Z).ToList();

            using (var csv = new StreamWriter(Path.Combine(outDir, $"{studyId}.csv")))
            {
                csv.WriteLine("slice;z;" + string.Join(';', Enumerable.Range(0, 256).Select(b => $"b{b}")));
                for (int i = 0; i < ordered.Count; i++)
                {
                    csv.WriteLine($"{i};{Fmt(ordered[i].Z)};{string.Join(';', ordered[i].Histogram)}");
                }
            }

            // Head at the top of the image: z grows towards the head, image rows grow downwards.
            var rows = ordered.Select(s => s.MipRow).Reverse().ToArray();
            DrawSliceRuler(rows);
            WriteGrayscalePng(Path.Combine(outDir, $"{studyId}.png"), rows, columns);

            sheet.Add((studyId, Downscale(rows, columns, SheetDownscale), columns / SheetDownscale, rows.Length));
            if (sheet.Count == StudiesPerSheet)
            {
                WriteSheet(outDir, ++sheetNumber, sheet, index);
                sheet.Clear();
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"skip {studyId}: {ex.GetType().Name} {ex.Message}");
        }
    }

    if (sheet.Count > 0)
    {
        WriteSheet(outDir, ++sheetNumber, sheet, index);
    }
}

// Panels side by side, padded to the tallest, separated by a white column.
static void WriteSheet(string outDir, int sheetNumber, List<(string StudyId, byte[][] Rows, int Width, int Slices)> panels, StreamWriter index)
{
    const int Gutter = 4;
    int height = panels.Max(p => p.Rows.Length);
    int width = panels.Sum(p => p.Width + Gutter) - Gutter;

    var sheetRows = new byte[height][];
    for (int y = 0; y < height; y++)
    {
        sheetRows[y] = new byte[width];
        int x = 0;
        foreach (var panel in panels)
        {
            if (y < panel.Rows.Length)
            {
                Array.Copy(panel.Rows[y], 0, sheetRows[y], x, panel.Width);
            }

            x += panel.Width;
            if (x < width)
            {
                sheetRows[y][x] = 255;   // gutter marker, one column is enough to separate
                x += Gutter;
            }
        }
    }

    for (int i = 0; i < panels.Count; i++)
    {
        index.WriteLine($"{sheetNumber};{i + 1};{panels[i].StudyId};{panels[i].Slices}");
    }

    index.Flush();
    WriteGrayscalePng(Path.Combine(outDir, $"sheet{sheetNumber:00}.png"), sheetRows, width);
    Console.Error.WriteLine($"sheet{sheetNumber:00}: {string.Join(", ", panels.Select(p => p.StudyId))}");
}

// Max-pooled, so ruler ticks and thin bone survive the shrink (an average would blur them).
static byte[][] Downscale(byte[][] rows, int width, int factor)
{
    var output = new byte[rows.Length / factor][];
    for (int y = 0; y < output.Length; y++)
    {
        output[y] = new byte[width / factor];
        for (int x = 0; x < output[y].Length; x++)
        {
            byte max = 0;
            for (int dy = 0; dy < factor; dy++)
            {
                for (int dx = 0; dx < factor; dx++)
                {
                    max = Math.Max(max, rows[(y * factor) + dy][(x * factor) + dx]);
                }
            }

            output[y][x] = max;
        }
    }

    return output;
}

// Grid search over the three settings, scored against manual annotations.
// annotations.csv: studyKey;bifurcationSlice, studyKey being StudyKey(study folder name).
// Hashed so the file can live in Git: repository standards keep patient-linked
// identifiers out of the tree, and the key is recomputable by anyone holding the dataset.
static void Sweep(string profileDir, string annotationsPath)
{
    var annotations = File.ReadAllLines(annotationsPath)
        .Where(line => !line.StartsWith('#') && line.Contains(';'))
        .Skip(1)   // header, once the comments are out of the way
        .Select(line => line.Split(';'))
        .ToDictionary(parts => parts[0].Trim(), parts => int.Parse(parts[1], CultureInfo.InvariantCulture));

    var curves = new Dictionary<string, (double[] RatiosByThreshold, int[][] Histograms)>();
    foreach (var path in Directory.GetFiles(profileDir, "*.csv").Order())
    {
        string studyId = Path.GetFileNameWithoutExtension(path);
        if (!annotations.ContainsKey(StudyKey(studyId)))
        {
            continue;
        }

        var histograms = File.ReadLines(path).Skip(1)
            .Select(line => line.Split(';').Skip(2).Select(int.Parse).ToArray())
            .ToArray();
        curves[studyId] = ([], histograms);
    }

    Console.WriteLine("searchRangeFraction;boundaryRatioOfPeak;airThreshold;marginSlices;contained;total;containedPct;meanKeptPct");

    (double Search, double Boundary, int Air, int Margin, int Contained, double Kept) best = default;

    foreach (double searchRange in new[] { 0.10, 0.15, 0.20, 0.25, 0.30, 0.35, 0.40, 0.45, 0.50 })
    {
        foreach (double boundary in new[] { 0.70, 0.75, 0.80, 0.85, 0.90, 0.95, 0.98 })
        {
            foreach (int airThreshold in new[] { 5, 10, 20, 40, 60, 80, 100, 120 })
            {
            foreach (int margin in new[] { 0, 20, 40, 60, 80 })
            {
                int contained = 0;
                double keptSum = 0;

                foreach (var (studyId, curve) in curves)
                {
                    var result = Detect(curve.Histograms, searchRange, boundary, airThreshold, margin);
                    int bifurcation = annotations[StudyKey(studyId)];
                    if (bifurcation >= result.NeckTop && bifurcation <= result.NeckBottom)
                    {
                        contained++;
                    }

                    keptSum += (result.NeckBottom - result.NeckTop + 1) / (double)curve.Histograms.Length;
                }

                double kept = 100.0 * keptSum / curves.Count;
                Console.WriteLine(string.Join(';', [
                    Fmt(searchRange), Fmt(boundary), airThreshold.ToString(CultureInfo.InvariantCulture),
                    margin.ToString(CultureInfo.InvariantCulture),
                    contained.ToString(CultureInfo.InvariantCulture),
                    curves.Count.ToString(CultureInfo.InvariantCulture),
                    Fmt(100.0 * contained / curves.Count),
                    Fmt(kept),
                ]));

                // Ties broken on the narrower crop: same containment for fewer slices sent.
                if (contained > best.Contained || (contained == best.Contained && kept < best.Kept))
                {
                    best = (searchRange, boundary, airThreshold, margin, contained, kept);
                }
            }
            }
        }
    }

    // Per-study detail for the winner: a failure above the range and one below call for
    // different fixes, and the aggregate percentage hides which one happened.
    Console.Error.WriteLine($"best: search={Fmt(best.Search)} boundary={Fmt(best.Boundary)} air={best.Air} margin={best.Margin} -> {best.Contained}/{curves.Count}");
    Console.Error.WriteLine("study;slices;neckTop;bestSlice;neckBottom;bifurcation;verdict");
    foreach (var (studyId, curve) in curves)
    {
        var result = Detect(curve.Histograms, best.Search, best.Boundary, best.Air, best.Margin);
        int bifurcation = annotations[StudyKey(studyId)];
        // Indices grow towards the head, so NeckTop is the caudal end of the kept range.
        string verdict = bifurcation < result.NeckTop ? "missed_under_neckTop"
            : bifurcation > result.NeckBottom ? "missed_over_neckBottom"
            : "ok";
        Console.Error.WriteLine($"{studyId};{curve.Histograms.Length};{result.NeckTop};{result.BestSlice};{result.NeckBottom};{bifurcation};{verdict}");
    }
}

// Same window and same selection as DetectNeckAsync; only the ratios come from cache.
static NeckDetectionResult Detect(int[][] histograms, double searchRangeFraction, double boundaryRatioOfPeak, int airThreshold, int marginSlices)
{
    var (centerSlice, startSlice, endSlice) = NeckDetectionService.SearchWindow(histograms.Length, searchRangeFraction);

    var ratios = new Dictionary<int, double>();
    for (int i = startSlice; i <= endSlice; i++)
    {
        long empty = 0;
        long total = 0;
        for (int bin = 0; bin < histograms[i].Length; bin++)
        {
            total += histograms[i][bin];
            if (bin < airThreshold)
            {
                empty += histograms[i][bin];
            }
        }

        ratios[i] = (double)empty / total;
    }

    return NeckDetectionService.SelectNeckRange(ratios, centerSlice, boundaryRatioOfPeak, marginSlices);
}

// Ticks on the left edge so a range read off the image maps back to slice indices:
// long tick every 100 slices, short every 50. rows[0] is the head-most slice.
static void DrawSliceRuler(byte[][] rows)
{
    for (int i = 0; i < rows.Length; i++)
    {
        int sliceIndex = rows.Length - 1 - i;
        int length = sliceIndex % 100 == 0 ? 24 : sliceIndex % 50 == 0 ? 12 : 0;
        for (int x = 0; x < length && x < rows[i].Length; x++)
        {
            rows[i][x] = 255;
        }
    }
}

// Series worth profiling: enough slices, and a supra-aortic trunks acquisition —
// the carotids are not in a skull or a chest series.
static List<string> CarotidSeries(string root)
{
    var found = new List<string>();
    foreach (var dir in SeriesDirectories(root))
    {
        var files = Directory.GetFiles(dir, "*.dcm");
        if (files.Length < MinSlicesPerSeries)
        {
            continue;
        }

        try
        {
            if (Description(DICOMObject.Read(files[0])).StartsWith("TSA", StringComparison.OrdinalIgnoreCase))
            {
                found.Add(dir);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"skip {StudyId(root, dir)}: {ex.GetType().Name} {ex.Message}");
        }
    }

    return found;
}

static IEnumerable<string> SeriesDirectories(string root) =>
    Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories)
        .Where(d => Directory.EnumerateFiles(d, "*.dcm").Any())
        .Order();

// Stable, non-reversible handle on a study folder: keeps anonymised-but-patient-linked
// folder names out of the committed annotation files.
static string StudyKey(string studyId) =>
    Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(studyId)))[..12].ToLowerInvariant();

static string StudyId(string root, string seriesDir) =>
    Path.GetRelativePath(root, seriesDir).Split(Path.DirectorySeparatorChar)[0];

static string Description(DICOMObject dicom) =>
    (dicom.FindFirst(TagHelper.SeriesDescription)?.DData?.ToString() ?? "").Replace(';', ',').Trim();

static string Fmt(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

// Minimal 8-bit grayscale PNG. Avoids dragging an imaging dependency into a throwaway tool.
static void WriteGrayscalePng(string path, byte[][] rows, int width)
{
    using var file = File.Create(path);
    file.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);

    var header = new List<byte>();
    header.AddRange(BigEndian(width));
    header.AddRange(BigEndian(rows.Length));
    header.AddRange([8, 0, 0, 0, 0]);   // 8 bits, grayscale, no interlace
    WriteChunk(file, "IHDR", header.ToArray());

    using var raw = new MemoryStream();
    foreach (var row in rows)
    {
        raw.WriteByte(0);   // filter: none
        raw.Write(row, 0, width);
    }

    using var deflated = new MemoryStream();
    using (var zlib = new ZLibStream(deflated, CompressionLevel.Optimal, leaveOpen: true))
    {
        raw.Position = 0;
        raw.CopyTo(zlib);
    }

    WriteChunk(file, "IDAT", deflated.ToArray());
    WriteChunk(file, "IEND", []);
}

static void WriteChunk(Stream stream, string type, byte[] data)
{
    var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
    stream.Write(BigEndian(data.Length));
    stream.Write(typeBytes);
    stream.Write(data);
    stream.Write(BigEndian(unchecked((int)Crc32([.. typeBytes, .. data]))));
}

static byte[] BigEndian(int value) =>
    [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];

static uint Crc32(byte[] data)
{
    uint crc = 0xFFFFFFFF;
    foreach (byte b in data)
    {
        crc ^= b;
        for (int i = 0; i < 8; i++)
        {
            crc = (crc >> 1) ^ (0xEDB88320 & (uint)(-(crc & 1)));
        }
    }

    return crc ^ 0xFFFFFFFF;
}
