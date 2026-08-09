"""Mesure la jointure entre BaseCarotideAnonymisee.xlsx et les etudes DICOM.

Ne sort que des agregats : aucune ligne patient, aucun identifiant, jamais.
Les chiffres publies dans docs/DATASET.md viennent d'ici.

    python -m venv .venv && .venv/Scripts/pip install pydicom openpyxl
    .venv/Scripts/python backend/tools/dataset-linkage.py [racine du dataset]

ponytail: pydicom/openpyxl ne sont pas des dependances du projet (script one-shot,
le dataset est fige) ; venv jetable plutot qu'alourdir backend/.
"""

import collections
import datetime
import statistics
import sys
from pathlib import Path

import openpyxl
import pydicom

DEFAULT_ROOT = Path(__file__).resolve().parents[2] / "data" / "dataset_chu_nice_2020_2021"
XLSX = "BaseCarotideAnonymisée.xlsx"
KEY = "CODES"  # colonne portant le nom du dossier d'etude DICOM
OUTCOMES = ["cplication J30", "cplction N (stroke + periph)", "cplction C ", "Hématomes", "re inter"]
MIN_SLICES = 40  # meme seuil que tools/neck-validation.cs


def read_sheet(path: Path) -> tuple[list[str], list[tuple]]:
    ws = openpyxl.load_workbook(path, data_only=True).worksheets[0]
    rows = list(ws.iter_rows(values_only=True))
    return [str(h) for h in rows[0]], rows[1:]


def print_quality(header: list[str], raw: list[tuple], rows: list[tuple]) -> None:
    """Etat de proprete du tableur : ce qu'un consommateur devrait normaliser."""
    print(f"lignes fantomes ('Ordre tout' vide) : {len(raw) - len(rows)}")
    print(f"intitules avec espace parasite      : {[h for h in header if h != h.strip()]}")
    print(f"lignes dupliquees                   : {len(rows) - len({tuple(map(str, r)) for r in rows})}")
    pairs = {(str(r[header.index("DDN")]), str(r[header.index("DI")])) for r in rows}
    print(f"couples (DDN, DI) en double         : {len(rows) - len(pairs)}")
    calc, rnd = header.index("Age calcul"), header.index("Age arrondi")
    incoherent = sum(1 for r in rows if abs(round(float(r[calc])) - int(r[rnd])) > 1)
    print(f"'Age calcul' incoherent avec 'Age arrondi' : {incoherent}")
    for i, name in enumerate(header):
        values = [r[i] for r in rows]
        types = collections.Counter(type(v).__name__ for v in values if v is not None)
        empty = sum(v is None for v in values)
        if len(types) > 1 or empty:
            print(f"  {name!r:32} vides={empty:3d} types={dict(types)}")


def study_tags(study_dir: Path) -> dict[str, str]:
    """Tags d'identification lus sur un seul fichier de l'etude (ils sont constants dessus)."""
    first = next(study_dir.rglob("*.dcm"))
    ds = pydicom.dcmread(first, stop_before_pixels=True, force=True)
    return {t: str(getattr(ds, t, "")) for t in ("PatientID", "PatientSex", "StudyDate", "StudyDescription")}


def has_tsa_series(study_dir: Path) -> bool:
    """Vrai si l'etude porte une serie carotidienne exploitable.

    Convention du README : SeriesDescription commencant par TSA.
    """
    for series in (x for sub in study_dir.iterdir() if sub.is_dir() for x in sub.iterdir() if x.is_dir()):
        first = next(series.glob("*.dcm"), None)
        if first is None:
            continue
        ds = pydicom.dcmread(first, stop_before_pixels=True, force=True)
        if str(getattr(ds, "SeriesDescription", "")).upper().startswith("TSA"):
            if sum(1 for _ in series.glob("*.dcm")) >= MIN_SLICES:
                return True
    return False


def main() -> None:
    sys.stdout.reconfigure(errors="replace")  # consoles cp1252
    root = Path(sys.argv[1]) if len(sys.argv) > 1 else DEFAULT_ROOT
    header, raw = read_sheet(root / XLSX)
    rows = [r for r in raw if r[0] is not None]  # 'Ordre tout' vide = ligne fantome
    col = {name: i for i, name in enumerate(header)}
    studies = {p.name: p for p in sorted((root / "scan").iterdir()) if p.is_dir()}

    print(f"tableur : {len(rows)} lignes utiles, {len(header)} colonnes")
    print(f"etudes  : {len(studies)} dossiers")

    print("\n== proprete du tableur ==")
    print_quality(header, raw, rows)

    keyed = {str(r[col[KEY]]).strip(): r for r in rows if r[col[KEY]]}
    matched = {k: (r, studies[k]) for k, r in keyed.items() if k in studies}
    print(f"\n== jointure par la colonne {KEY!r} ==")
    print(f"lignes portant un code : {len(keyed)}")
    print(f"appariees a un dossier : {len(matched)}")
    print(f"codes sans dossier     : {sorted(set(keyed) - set(studies))}")
    print(f"dossiers sans code     : {sorted(set(studies) - set(keyed))}")

    print("\n== controle de la jointure (tableur vs tags DICOM) ==")
    sex = collections.Counter()
    deltas, pids, descr = [], set(), collections.Counter()
    for row, path in matched.values():
        tags = study_tags(path)
        sex[(row[col["femme/homme"]], tags["PatientSex"])] += 1
        pids.add(tags["PatientID"])
        descr[tags["StudyDescription"]] += 1
        di = row[col["DI"]]
        if tags["StudyDate"] and isinstance(di, datetime.datetime):
            deltas.append((datetime.datetime.strptime(tags["StudyDate"], "%Y%m%d") - di).days)
    total = sum(sex.values())
    agree = sum(n for (fh, s), n in sex.items() if (fh == 1) == (s == "M"))
    print(f"sexe concordant (1=homme, 0=femme) : {agree}/{total}")
    print(f"detail : { {f'{k[0]}/{k[1]}': v for k, v in sorted(sex.items(), key=lambda x: -x[1])} }")
    median = statistics.median(deltas)
    print(f"StudyDate - DI (jours) : n={len(deltas)} min={min(deltas)} median={median} max={max(deltas)}")
    before, within_year = sum(d <= 0 for d in deltas), sum(-365 <= d <= 0 for d in deltas)
    print(f"  scan avant l'intervention : {before}  dont dans l'annee : {within_year}")
    print(f"PatientID distincts sur les etudes appariees : {len(pids)}")

    print("\n== couverture carotidienne ==")
    usable = [row for row, path in matched.values() if has_tsa_series(path)]
    print(f"etudes appariees portant une serie TSA de >= {MIN_SLICES} coupes : {len(usable)}/{len(matched)}")

    print("\n== issues operatoires ==")
    for label, subset in (("appariees", [r for r, _ in matched.values()]), ("+ serie TSA", usable)):
        print(f"-- {label} (n={len(subset)})")
        for name in OUTCOMES:
            c = collections.Counter("vide" if r[col[name]] is None else str(r[col[name]]) for r in subset)
            print(f"   {name!r:36} {dict(c.most_common())}")

    print("\nStudyDescription des etudes appariees :")
    for d, n in descr.most_common():
        print(f"{n:4d}  {d}")


if __name__ == "__main__":
    main()
