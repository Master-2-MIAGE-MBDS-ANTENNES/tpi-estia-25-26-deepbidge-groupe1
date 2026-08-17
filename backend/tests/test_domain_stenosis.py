import math

import pytest

from domain.stenosis import (
    MIN_LUMEN_AREA_MM2,
    StenosisMeasurementError,
    corroborated,
    lumen_diameters_mm,
    measure_stenosis,
)

SPACING = (0.5, 0.5)


def _area_px2(diameter_mm: float, spacing: tuple[float, float] = SPACING) -> float:
    """Lumen area in px^2 whose equivalent-circle diameter is diameter_mm."""
    return math.pi * (diameter_mm / 2.0) ** 2 / (spacing[0] * spacing[1])


class TestLumenDiametersMm:
    def test_uses_both_pixel_spacing_components(self) -> None:
        square = lumen_diameters_mm([100.0], (0.5, 0.5))
        anisotropic = lumen_diameters_mm([100.0], (0.5, 1.0))

        assert anisotropic[0] == pytest.approx(square[0] * math.sqrt(2.0))

    def test_area_converts_to_equivalent_circle_diameter(self) -> None:
        # 100 px^2 at 0.5 mm/px = 25 mm^2 -> d = 2*sqrt(25/pi)
        assert lumen_diameters_mm([100.0], SPACING)[0] == pytest.approx(2.0 * math.sqrt(25.0 / math.pi))

    def test_noise_sized_contour_is_not_a_lumen(self) -> None:
        below_floor_px2 = (MIN_LUMEN_AREA_MM2 / (SPACING[0] * SPACING[1])) * 0.9
        assert lumen_diameters_mm([below_floor_px2, 0.0], SPACING) == [0.0, 0.0]

    def test_the_noise_floor_means_the_same_size_whatever_the_grid(self) -> None:
        # It used to be counted in px2, so it stood for 0.5 mm2 on a cervical crop and
        # 9.7 mm2 -- a 3.5 mm lumen -- on a whole slice squeezed onto the same grid,
        # deleting every lesion past roughly 60% NASCET.
        lesion_mm2 = 2.5  # a 1.8 mm lumen: NASCET 70% against a 6 mm distal
        for spacing in ((0.1, 0.1), (0.45, 0.45), (1.556, 1.556)):
            area_px2 = lesion_mm2 / (spacing[0] * spacing[1])

            assert lumen_diameters_mm([area_px2], spacing)[0] > 0.0, spacing

    @pytest.mark.parametrize("spacing", [(0.0, 0.5), (0.5, 0.0), (-0.5, 0.5)])
    def test_missing_pixel_spacing_fails_explicitly(self, spacing: tuple[float, float]) -> None:
        with pytest.raises(StenosisMeasurementError) as raised:
            lumen_diameters_mm([100.0], spacing)

        assert raised.value.code == "PIXEL_SPACING_INVALID"

    def test_empty_series_yields_no_diameter(self) -> None:
        assert lumen_diameters_mm([], SPACING) == []

    def test_contour_too_wide_for_a_carotid_is_not_a_lumen(self) -> None:
        # The jugular sits against the carotid and is the larger of the two; measuring it
        # as a lumen inflates the reference calibre and with it the reported degree.
        assert lumen_diameters_mm([_area_px2(16.0)], SPACING) == [0.0]

    def test_the_bulb_calibre_survives_the_upper_bound(self) -> None:
        # The bulb is the widest part of the vessel and the reference ECST divides by:
        # a bound tight enough to catch a jugular would delete it.
        assert lumen_diameters_mm([_area_px2(11.0)], SPACING)[0] == pytest.approx(11.0, abs=0.01)


class TestCorroborated:
    def test_a_lumen_no_neighbouring_slice_confirms_is_dropped(self) -> None:
        assert corroborated([0.0, 0.0, 4.0, 0.0, 0.0]) == [0.0, 0.0, 0.0, 0.0, 0.0]

    def test_a_lumen_a_neighbour_confirms_is_kept(self) -> None:
        assert corroborated([0.0, 5.0, 4.0, 0.0]) == [0.0, 5.0, 4.0, 0.0]

    def test_values_are_never_rewritten_so_a_short_lesion_survives(self) -> None:
        # Smoothing the profile would raise the 2.0 back towards its neighbours and erase
        # exactly the lesion being looked for.
        assert corroborated([6.0, 2.0, 6.0]) == [6.0, 2.0, 6.0]

    def test_a_single_slice_has_nothing_to_corroborate_against(self) -> None:
        assert corroborated([4.0]) == [4.0]


class TestMeasureStenosis:
    def test_nascet_and_ecst_on_a_known_lesion(self) -> None:
        # Bulb 8 mm below, distal ICA 5 mm above, 2.5 mm residual lumen at the lesion.
        areas = [_area_px2(d) for d in (8.0, 8.0, 8.0, 2.5, 5.0, 5.0, 5.0)]

        result = measure_stenosis(areas, SPACING)

        assert result.d_stenosis_mm == pytest.approx(2.5, abs=0.01)
        assert result.d_distal_mm == pytest.approx(5.0, abs=0.01)
        assert result.d_bulb_mm == pytest.approx(8.0, abs=0.01)
        assert result.nascet_percent == pytest.approx(50.0, abs=0.1)
        assert result.ecst_percent == pytest.approx(68.75, abs=0.1)
        assert result.stenosis_slice_index == 3
        assert result.slices_measured == 7
        assert result.confidence == 1.0

    def test_ecst_is_always_at_least_nascet(self) -> None:
        for areas in (
            [_area_px2(d) for d in (8.0, 8.0, 8.0, 2.5, 5.0, 5.0, 5.0)],
            [_area_px2(d) for d in (5.0, 5.0, 5.0, 2.5, 8.0, 8.0, 8.0)],
            [_area_px2(d) for d in (4.0, 4.0, 4.0, 3.9, 4.0, 4.0, 4.0)],
        ):
            result = measure_stenosis(areas, SPACING)

            assert result.ecst_percent >= result.nascet_percent

    def test_bulb_side_is_found_whatever_the_slice_order(self) -> None:
        cranio_caudal = [_area_px2(d) for d in (5.0, 5.0, 5.0, 2.5, 8.0, 8.0, 8.0)]

        result = measure_stenosis(cranio_caudal, SPACING)

        assert result.d_bulb_mm == pytest.approx(8.0, abs=0.01)
        assert result.d_distal_mm == pytest.approx(5.0, abs=0.01)

    def test_uniform_calibre_never_reports_a_negative_percentage(self) -> None:
        areas = [_area_px2(d) for d in (5.2, 5.0, 5.0, 5.0, 5.2)]

        result = measure_stenosis(areas, SPACING)

        assert result.nascet_percent == 0.0
        assert result.ecst_percent < 5.0

    def test_unsegmented_slices_lower_the_confidence(self) -> None:
        areas = [_area_px2(d) for d in (8.0, 8.0, 8.0, 2.5, 5.0, 5.0, 5.0)] + [0.0, 0.0, 0.0]

        result = measure_stenosis(areas, SPACING)

        assert result.slices_measured == 7
        assert result.confidence == pytest.approx(0.7)

    def test_short_reference_segment_lowers_the_confidence(self) -> None:
        areas = [_area_px2(d) for d in (8.0, 2.5, 5.0, 5.0, 5.0)]

        result = measure_stenosis(areas, SPACING)

        assert result.confidence == pytest.approx(1.0 / 3.0, abs=0.001)

    def test_empty_mask_fails_instead_of_returning_zero(self) -> None:
        with pytest.raises(StenosisMeasurementError) as raised:
            measure_stenosis([0.0, 0.0, 0.0], SPACING)

        assert raised.value.code == "LUMEN_NOT_SEGMENTED"

    def test_empty_series_fails_instead_of_returning_zero(self) -> None:
        with pytest.raises(StenosisMeasurementError) as raised:
            measure_stenosis([], SPACING)

        assert raised.value.code == "LUMEN_NOT_SEGMENTED"

    @pytest.mark.parametrize(
        "diameters",
        [
            (2.5, 5.0, 5.0, 5.0),  # lesion on the first slice: no calibre before
            (5.0, 5.0, 5.0, 2.5),  # lesion on the last slice: no calibre after
            (2.5,),  # single slice: no reference at all
        ],
    )
    def test_missing_reference_calibre_fails_instead_of_returning_zero(
        self, diameters: tuple[float, ...]
    ) -> None:
        with pytest.raises(StenosisMeasurementError) as raised:
            measure_stenosis([_area_px2(d) for d in diameters], SPACING)

        assert raised.value.code == "REFERENCE_CALIBRE_MISSING"

    def test_missing_pixel_spacing_fails_before_any_measurement(self) -> None:
        areas = [_area_px2(d) for d in (8.0, 2.5, 5.0)]

        with pytest.raises(StenosisMeasurementError) as raised:
            measure_stenosis(areas, (0.0, 0.0))

        assert raised.value.code == "PIXEL_SPACING_INVALID"

    def test_distal_calibre_uses_the_median_not_a_single_slice(self) -> None:
        # One outlier slice at 9 mm on the distal side must not drive D_distal.
        areas = [_area_px2(d) for d in (8.0, 8.0, 8.0, 2.5, 5.0, 9.0, 5.0)]

        result = measure_stenosis(areas, SPACING)

        assert result.d_distal_mm == pytest.approx(5.0, abs=0.01)
