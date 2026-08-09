import pytest
import yaml

from domain.recommendation import (
    DISCLAIMER,
    NO_RULE_ID,
    RuleTable,
    RuleTableError,
    parse_rule_table,
    recommend,
)
from infrastructure.http.app import RULES_PATH


@pytest.fixture(scope="module")
def table() -> RuleTable:
    """The table actually shipped -- these tests are what validates rules.yaml."""
    return parse_rule_table(yaml.safe_load(RULES_PATH.read_text(encoding="utf-8")))


# (nascet_percent, symptomatic, age_years, sex) -> rule id, one entry per rule of rules.yaml.
CASES = [
    (30.0, None, None, None, "nascet-lt-50"),
    (60.0, True, 68.0, "F", "nascet-50-69-symptomatic-female"),
    (60.0, True, 68.0, "M", "nascet-50-69-symptomatic-male"),
    (60.0, True, 68.0, None, "nascet-50-69-symptomatic-unknown-sex"),
    (60.0, False, 68.0, "M", "nascet-50-69-asymptomatic"),
    (85.0, True, 68.0, "M", "nascet-ge-70-symptomatic"),
    (85.0, False, 82.0, "M", "nascet-ge-70-asymptomatic-elderly"),
    (85.0, False, 68.0, "M", "nascet-ge-70-asymptomatic"),
]


class TestShippedRuleTable:
    @pytest.mark.parametrize(("nascet", "symptomatic", "age", "sex", "expected_id"), CASES)
    def test_each_rule_fires_on_its_own_profile(
        self,
        table: RuleTable,
        nascet: float,
        symptomatic: bool | None,
        age: float | None,
        sex: str | None,
        expected_id: str,
    ) -> None:
        result = recommend(table, nascet, symptomatic=symptomatic, age_years=age, sex=sex)

        assert result.rule_id == expected_id
        assert result.rules_version == table.version
        assert result.text and result.rationale

    def test_every_rule_of_the_table_is_covered_above(self, table: RuleTable) -> None:
        assert {rule.id for rule in table.rules} == {case[-1] for case in CASES}

    @pytest.mark.parametrize("nascet", [49.99, 50.0, 69.99, 70.0])
    def test_thresholds_are_half_open_and_leave_no_gap(self, table: RuleTable, nascet: float) -> None:
        result = recommend(table, nascet, symptomatic=True, age_years=68.0, sex="M")

        assert result.rule_id != NO_RULE_ID

    def test_unknown_symptomatic_status_yields_no_silent_default(self, table: RuleTable) -> None:
        result = recommend(table, 85.0, symptomatic=None, age_years=68.0, sex="M")

        assert result.rule_id == NO_RULE_ID
        assert "symptomatique : inconnu" in result.rationale

    def test_unknown_age_falls_through_to_the_rule_without_age_condition(self, table: RuleTable) -> None:
        result = recommend(table, 85.0, symptomatic=False, age_years=None, sex="M")

        assert result.rule_id == "nascet-ge-70-asymptomatic"

    def test_every_recommendation_carries_the_disclaimer(self, table: RuleTable) -> None:
        for nascet, symptomatic, age, sex, _ in [*CASES, (85.0, None, None, None, NO_RULE_ID)]:
            result = recommend(table, nascet, symptomatic=symptomatic, age_years=age, sex=sex)

            assert result.disclaimer == DISCLAIMER
            assert "diagnostic" in result.disclaimer


class TestParseRuleTable:
    def test_unknown_condition_is_rejected_instead_of_silently_ignored(self) -> None:
        document = {
            "version": "1.0.0",
            "rules": [{"id": "r", "recommendation": "x", "rationale": "y", "nascet_mn": 50}],
        }

        with pytest.raises(RuleTableError, match="condition inconnue"):
            parse_rule_table(document)

    def test_rule_without_rationale_is_rejected(self) -> None:
        document = {"version": "1.0.0", "rules": [{"id": "r", "recommendation": "x"}]}

        with pytest.raises(RuleTableError):
            parse_rule_table(document)

    @pytest.mark.parametrize(
        "document",
        [
            {"rules": [{"id": "r", "recommendation": "x", "rationale": "y"}]},
            {"version": "", "rules": [{"id": "r", "recommendation": "x", "rationale": "y"}]},
        ],
    )
    def test_unversioned_table_is_rejected(self, document: object) -> None:
        with pytest.raises(RuleTableError, match="version"):
            parse_rule_table(document)

    @pytest.mark.parametrize("document", [{"version": "1.0.0", "rules": []}, "not-a-table", None])
    def test_empty_or_malformed_table_is_rejected(self, document: object) -> None:
        with pytest.raises(RuleTableError):
            parse_rule_table(document)
