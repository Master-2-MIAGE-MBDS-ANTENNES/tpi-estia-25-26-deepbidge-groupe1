"""Conduct to hold, derived from the NASCET degree by a versioned rule table.

The clinical thresholds live in ``rules.yaml``, never in nested ``if``s here: a medical
referent must be able to read and amend them without reading Python. This module only
parses that table and walks it.

Every output carries the rule that produced it (``rule_id``) and the table version, so a
displayed recommendation can always be traced back to the line that produced it. No rule
matching is an answer of its own ("avis specialise requis"), never a silent default.

Pure domain module: no IO, no YAML, no framework. The caller hands over an already
parsed document (see ``api/main.py``).
"""

import math
from dataclasses import dataclass, fields
from typing import Final

DISCLAIMER: Final = "Aide a la decision. Ne constitue pas un diagnostic."

NO_RULE_ID: Final = "no-rule-matched"
NO_RULE_TEXT: Final = "Avis specialise requis."


class RuleTableError(Exception):
    """The rule table is unusable. Raised at load time, never at decision time."""


@dataclass(frozen=True)
class Rule:
    """One line of ``rules.yaml``. An absent condition constrains nothing.

    Bounds are half-open (``min`` included, ``max`` excluded) so consecutive ranges
    cover the whole scale without overlap.
    """

    id: str
    recommendation: str
    rationale: str
    nascet_min: float = 0.0
    nascet_max: float = math.inf
    symptomatic: bool | None = None
    sex: str | None = None
    age_min: float | None = None
    age_max: float | None = None


@dataclass(frozen=True)
class RuleTable:
    version: str
    rules: tuple[Rule, ...]


@dataclass(frozen=True)
class Recommendation:
    """A conduct plus everything needed to audit it afterwards."""

    text: str
    rationale: str
    rule_id: str
    rules_version: str
    disclaimer: str = DISCLAIMER


_RULE_FIELDS: Final = frozenset(field.name for field in fields(Rule))


def parse_rule_table(document: object) -> RuleTable:
    """Validate the declarative table read from ``rules.yaml``.

    A misspelled condition would silently make a rule unreachable, so an unknown or
    missing key fails here, at load time, rather than at decision time.

    Raises:
        RuleTableError: table without a version, empty, or holding a malformed rule.
    """
    if not isinstance(document, dict):
        raise RuleTableError("Table de regles invalide : objet 'version' + 'rules' attendu.")

    version = document.get("version")
    if not isinstance(version, str) or not version:
        raise RuleTableError(
            "Table de regles sans 'version' : une recommandation non versionnee n'est pas tracable."
        )

    raw_rules = document.get("rules")
    if not isinstance(raw_rules, list) or not raw_rules:
        raise RuleTableError("Table de regles vide : aucune recommandation ne pourrait etre produite.")

    rules = []
    for raw in raw_rules:
        if not isinstance(raw, dict):
            raise RuleTableError(f"Regle non conforme : {raw!r}")
        unknown = sorted(set(raw) - _RULE_FIELDS)
        if unknown:
            raise RuleTableError(f"Regle {raw.get('id')!r} : condition inconnue {unknown}.")
        try:
            rules.append(Rule(**raw))
        except TypeError as error:
            raise RuleTableError(f"Regle {raw.get('id')!r} : {error}") from error

    return RuleTable(version=version, rules=tuple(rules))


def _matches(
    rule: Rule,
    nascet_percent: float,
    symptomatic: bool | None,
    age_years: float | None,
    sex: str | None,
) -> bool:
    """An unknown input never satisfies a rule that constrains it."""
    if not rule.nascet_min <= nascet_percent < rule.nascet_max:
        return False
    if rule.symptomatic is not None and rule.symptomatic != symptomatic:
        return False
    if rule.sex is not None and rule.sex != sex:
        return False
    if rule.age_min is not None and (age_years is None or age_years < rule.age_min):
        return False
    if rule.age_max is not None and (age_years is None or age_years >= rule.age_max):
        return False
    return True


def _shown(value: object) -> str:
    return "inconnu" if value is None else str(value)


def recommend(
    table: RuleTable,
    nascet_percent: float,
    *,
    symptomatic: bool | None = None,
    age_years: float | None = None,
    sex: str | None = None,
) -> Recommendation:
    """First matching rule wins -- the table is ordered from specific to general.

    ECST is deliberately not an input: the thresholds of the table are NASCET
    thresholds, and feeding it the (always higher) ECST value would overstate the
    conduct by one degree.
    """
    for rule in table.rules:
        if _matches(rule, nascet_percent, symptomatic, age_years, sex):
            return Recommendation(
                text=rule.recommendation,
                rationale=rule.rationale,
                rule_id=rule.id,
                rules_version=table.version,
            )

    return Recommendation(
        text=NO_RULE_TEXT,
        rationale=(
            f"Aucune regle de la table {table.version} ne couvre ce profil "
            f"(NASCET {nascet_percent:.1f} %, symptomatique : {_shown(symptomatic)}, "
            f"age : {_shown(age_years)}, sexe : {_shown(sex)})."
        ),
        rule_id=NO_RULE_ID,
        rules_version=table.version,
    )
