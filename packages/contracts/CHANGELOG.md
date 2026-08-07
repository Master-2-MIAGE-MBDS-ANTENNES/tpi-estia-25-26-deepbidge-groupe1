# Changelog du contrat HTTP

Toute rupture de compatibilité de `openapi.yaml` est listée ici (règles de contrat dans
`README.md` : « toute rupture ⇒ nouvelle version d'URL + entrée dans ce fichier »).

## 2.0.0 — 2026-08-07 (Objectif O2)

Rupture de compatibilité : `/api/v1/*` est **remplacé** par `/api/v2/*`, pas doublé.
L'heuristique en pixels annoncée comme abandonnée ci-dessous l'est effectivement — la
maintenir en parallèle aurait été maintenir un pourcentage sans fondement clinique.
Aucun consommateur n'était câblé sur la V1 (`apps/desktop` n'appelait encore aucun
endpoint), donc aucun client déployé ne casse.

- **Retiré.** `stenosis_left_heuristic_percent`, `stenosis_right_heuristic_percent`,
  `method: pixel_area_ratio_v1`, et le module `domain/stenosis_heuristic.py` avec eux.
- **Ajouté.** `left` / `right` : `nascet_percent` **et** `ecst_percent` en regard, plus
  les diamètres dont ils sont issus (`d_stenosis_mm`, `d_distal_mm`, `d_bulb_mm`),
  `stenosis_slice_index`, `slices_measured`, `confidence`.
  `method: nascet_ecst_lumen_equivalent_diameter_v2`.
- **Ajouté, obligatoire en entrée.** `pixel_spacing_mm` (`[ligne, colonne]`, les deux
  composantes). Absent, incomplet ou non positif ⇒ `422`. Aucun repli sur les pixels.
- **Erreur, jamais `0.0`.** Une carotide non mesurable (rien de segmenté, calibre de
  référence manquant d'un côté de la lésion) est `null` avec son code dans `warnings`.
  Les deux non mesurables ⇒ `422 STENOSIS_NOT_MEASURABLE`.
- `areas_{left,right}_px2` conservées, toujours en pixels carrés : ce sont les aires
  brutes de la segmentation, gardées pour le diagnostic, aucune mesure clinique n'en
  dépend.
- `GET /api/v2/health` renvoie `version: "2.0.0"`.

Client C# régénéré depuis ce contrat (`nswag run packages/contracts/nswag.json`).

## 1.0.0 — 2026-08-03 (Phase 4)

Premier contrat versionné. Remplace l'API Flask non contractualisée
(`StenoseDetection_U-Net/flask_api.py`, endpoints `/api/health`, `/api/detect-stenosis`,
`/api/process-single`).

- `GET /api/v1/health`, `POST /api/v1/detect-stenosis` uniquement. `/api/process-single`
  n'a aucun consommateur (`apps/desktop` n'appelle encore aucun endpoint) : abandonné,
  pas migré — cohérent avec « deux endpoints, pas plus tant qu'un besoin réel n'est pas
  démontré ».
- `/api/detect-stenosis-center` (chemin DICOM fourni par le client, path traversal)
  n'a jamais existé dans ce service : déjà fermé en Phase 1.
- **`stenosis_heuristic_percent` reste l'heuristique en pixels**, pas NASCET/ECST.
  Champ nommé explicitement (`method: pixel_area_ratio_v1`), pas `stenosis_percent` nu,
  pour ne pas laisser croire à une valeur clinique. Décision d'arbitrage utilisateur
  (2026-08-03) : Objectif O2 (Phase 6, stretch) n'est pas tiré dans cette itération.

**Rupture prévue, non encore faite :** quand O2 sera implémenté, la réponse gagnera
`nascet_percent` / `ecst_percent` (mm, via `PixelSpacing`) et `stenosis_heuristic_percent`
sera soit retiré soit requalifié `_legacy`. Ce sera une v2 de endpoint ou un champ
additif documenté ici le jour où c'est fait — pas avant.
