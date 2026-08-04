import pytest

from domain.stenosis_heuristic import calculate_stenosis


class TestCalculateStenosis:
    def test_empty_areas_return_zero(self) -> None:
        assert calculate_stenosis([], []) == (0.0, 0.0)

    def test_zero_max_area_avoids_division_by_zero(self) -> None:
        assert calculate_stenosis([0, 0], [10, 20]) == (0.0, 0.0)
        assert calculate_stenosis([10, 20], [0, 0]) == (0.0, 0.0)

    def test_computes_expected_percentage(self) -> None:
        stenosis_left, stenosis_right = calculate_stenosis([50, 100], [80, 80])

        assert stenosis_left == pytest.approx(14.64, abs=0.01)
        assert stenosis_right == pytest.approx(0.0, abs=0.01)
