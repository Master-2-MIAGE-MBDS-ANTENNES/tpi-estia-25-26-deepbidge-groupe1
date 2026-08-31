using DeepBridge.Desktop.Infrastructure.Reading;
using EvilDICOM.Core;
using EvilDICOM.Core.Element;
using EvilDICOM.Core.Helpers;
using EvilDICOM.Core.Interfaces;
using DateTime = System.DateTime;   // EvilDICOM.Core.Element has a DateTime element type

namespace DeepBridge.Dicom.Tests;

public class DicomMetadataMapperTests
{
    // Only the tags FromDicomObject reads without a null guard, plus whatever the test adds.
    private static DICOMObject Dicom(params IDICOMElement[] elements)
    {
        List<IDICOMElement> all =
        [
            new OtherByteString(TagHelper.PixelData, [0, 0]),
            new UnsignedShort(TagHelper.BitsAllocated, 16),
            new UnsignedShort(TagHelper.BitsStored, 16),
            new UnsignedShort(TagHelper.HighBit, 15),
            new UnsignedShort(TagHelper.PixelRepresentation, 0),
            new DecimalString(TagHelper.RescaleIntercept, -1024d),
            new DecimalString(TagHelper.RescaleSlope, 1d),
            .. elements,
        ];
        return new DICOMObject(all);
    }

    [Fact]
    public void KeepsBothPixelSpacingComponents()
    {
        var dicom = Dicom(new DecimalString(TagHelper.PixelSpacing, [0.488, 0.625]));

        var metadata = DicomMetadataMapper.FromDicomObject(dicom);

        Assert.Equal(0.488, metadata.PixelSpacingRow);
        Assert.Equal(0.625, metadata.PixelSpacingColumn);
    }

    [Fact]
    public void LeavesPixelSpacingNull_WhenTagIsAbsent()
    {
        var metadata = DicomMetadataMapper.FromDicomObject(Dicom());

        Assert.Null(metadata.PixelSpacingRow);
        Assert.Null(metadata.PixelSpacingColumn);
    }

    [Fact]
    public void LeavesPixelSpacingNull_WhenOnlyOneComponentIsPresent()
    {
        var dicom = Dicom(new DecimalString(TagHelper.PixelSpacing, 0.488));

        var metadata = DicomMetadataMapper.FromDicomObject(dicom);

        Assert.Null(metadata.PixelSpacingRow);
        Assert.Null(metadata.PixelSpacingColumn);
    }

    [Theory]
    [InlineData("065Y", 65)]
    [InlineData("018M", 1)]
    [InlineData("030D", 0)]
    public void ReadsAgeFromPatientAgeTag(string ageString, int expectedYears)
    {
        var dicom = Dicom(new AgeString(TagHelper.PatientAge, ageString));

        var metadata = DicomMetadataMapper.FromDicomObject(dicom);

        Assert.Equal(expectedYears, metadata.PatientAgeYears);
    }

    [Fact]
    public void DerivesAgeFromBirthAndStudyDate_WhenPatientAgeTagIsAbsent()
    {
        var dicom = Dicom(
            new Date(TagHelper.PatientBirthDate, new DateTime(1960, 6, 15)),
            new Date(TagHelper.StudyDate, new DateTime(2026, 6, 14)));

        var metadata = DicomMetadataMapper.FromDicomObject(dicom);

        // Birthday not reached yet on the study date.
        Assert.Equal(65, metadata.PatientAgeYears);
        Assert.Equal(new DateTime(1960, 6, 15), metadata.PatientBirthDate);
        Assert.Equal(new DateTime(2026, 6, 14), metadata.StudyDate);
    }

    [Fact]
    public void LeavesAgeNull_WhenNeitherTagNorDatesArePresent()
    {
        var metadata = DicomMetadataMapper.FromDicomObject(Dicom());

        Assert.Null(metadata.PatientAgeYears);
        Assert.Null(metadata.PatientBirthDate);
        Assert.Null(metadata.StudyDate);
    }

    [Fact]
    public void LeavesAgeNull_WhenBirthDateHasNoStudyDateToCompareWith()
    {
        var dicom = Dicom(new Date(TagHelper.PatientBirthDate, new DateTime(1960, 6, 15)));

        var metadata = DicomMetadataMapper.FromDicomObject(dicom);

        Assert.Null(metadata.PatientAgeYears);
    }
}
