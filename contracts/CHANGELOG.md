# Changelog du contrat HTTP

Toute rupture de compatibilité de `openapi.yaml` est listée ici (règle du `README.md` :
« toute rupture ⇒ nouvelle version d'URL + entrée dans ce fichier »). Le détail des mesures
et du raisonnement derrière chaque changement est dans `docs/HISTORY.md`.

## 2.2.0 — 2026-08-17 : le modèle change, et avec lui toutes les valeurs rendues

Aucun changement de schéma. Ce qui change, ce sont les valeurs.

- Le service charge `carotide_detector_v3.h5` à la place de v2 (Dice 0,027 → 0,741).
- La paire de contours vient des deux côtés de la ligne médiane, plus des deux plus grosses
  taches du masque → moins de côtés `null`, `masks` montre les deux vaisseaux.
- Deux règles de plausibilité écartent un contour avant la mesure (diamètre > 14 mm, ou
  lumière non confirmée par une coupe voisine) → peuvent rendre un côté `null`.
- Le plancher de bruit est compté en mm², plus en pixels → degrés plus élevés sur les séries
  en pleine résolution.

Aucune action client. Un compte rendu produit avant cette date porte des degrés calculés sur
une segmentation qui ne tenait pas ; la sévérité reste sous-estimée après ce changement aussi
— détail dans `docs/HISTORY.md`, annexe *Modèle*.

## 2.1.0 — 2026-08-16 : `left` et `right` désignent enfin les bons côtés

Aucun changement de schéma. Ce qui change : les **valeurs** de `left`, `right`,
`areas_left_px2`, `areas_right_px2`, `recommendation_left`, `recommendation_right`.

- Les deux côtés étaient intervertis (attribution par abscisse au lieu de la position par
  rapport à la ligne médiane).
- Effet attendu : davantage de côtés `null` (motif dans `warnings`) plutôt qu'un NASCET
  calculé sur deux vaisseaux du même côté sans signal.
- Aucune action client. Un compte rendu produit avant cette date porte les côtés inversés.

Hypothèse posée dans le code : `ImageOrientationPatient = [1,0,0,0,1,0]`. Une acquisition
d'orientation différente doit transmettre la sienne avec la requête.

## 2.1.0 — 2026-08-11 : `masks` montre ce qui a été mesuré (#36)

Aucun changement de schéma. Ce qui change : le **contenu** de `masks`, réduit aux deux
contours retenus par la mesure (`areas_left_px2` / `areas_right_px2`) au lieu du masque brut
du modèle. Aucune action client.

Correction de mesure au passage (sans effet de contrat) : la sélection des deux contours
prenait les deux plus à gauche au lieu des deux plus grands.

## 2.1.0 — 2026-08-11 : `pixel_spacing_mm` redit ce qu'il décrit (#34)

Aucun changement de schéma. Ce qui change : la **définition** d'un champ existant.

- `pixel_spacing_mm` est l'échelle des images **envoyées**, pas celle de la grille
  d'acquisition (tag DICOM 0028,0030) : un client qui redimensionne ses coupes doit
  appliquer le même rapport au spacing.
- `areas_{left,right}_px2` restent explicitement les aires des `masks` renvoyés, pas des
  images envoyées.
- NASCET et ECST (rapports de diamètres) ne bougent pas ; `d_stenosis_mm`, `d_distal_mm` et
  `d_bulb_mm` doublent sur une série 512² analysée par `desktop`.

Client C# régénéré (`nswag run contracts/nswag.json`).

## 2.1.0 — 2026-08-08 (Objectif O3, MVP)

Additif, aucune rupture : nouveaux champs d'entrée optionnels, nouveaux champs de sortie
`nullable`. Un client 2.0.0 continue de fonctionner sans modification.

- Ajouté en sortie : `recommendation_left` / `recommendation_right` (`text`, `rationale`,
  `rule_id`, `rules_version`, `disclaimer`), `null` si non mesurable.
- Ajouté en entrée, optionnel : `symptomatic`, `patient_age_years`, `patient_sex`. Absents,
  la sortie vaut `no-rule-matched` (avis spécialisé requis), jamais de valeur par défaut.
- La recommandation dérive du seul `nascet_percent`.
- Non validé cliniquement : seuils issus de `backend/src/domain/rules.yaml`, à faire relire
  par un référent médical.
- `GET /api/v2/health` renvoie `version: "2.1.0"`.

Client C# régénéré. Consommé par `desktop/src/DeepBridge.Desktop` depuis le 2026-08-09.

## 2.0.0 — 2026-08-07 (Objectif O2)

Rupture de compatibilité : `/api/v1/*` remplacé par `/api/v2/*`. Aucun consommateur n'était
câblé sur la V1, donc aucun client déployé ne casse.

- Retiré : `stenosis_left_heuristic_percent`, `stenosis_right_heuristic_percent`,
  `method: pixel_area_ratio_v1`.
- Ajouté : `left` / `right` avec `nascet_percent` et `ecst_percent`, les diamètres associés
  (`d_stenosis_mm`, `d_distal_mm`, `d_bulb_mm`), `stenosis_slice_index`, `slices_measured`,
  `confidence`. `method: nascet_ecst_lumen_equivalent_diameter_v2`.
- Ajouté, obligatoire en entrée : `pixel_spacing_mm`. Absent, incomplet ou non positif ⇒
  `422`. Aucun repli sur les pixels.
- Erreur, jamais `0.0` : une carotide non mesurable est `null` avec son code dans
  `warnings` ; les deux non mesurables ⇒ `422 STENOSIS_NOT_MEASURABLE`.
- `areas_{left,right}_px2` conservées, en pixels carrés (diagnostic uniquement).
- `GET /api/v2/health` renvoie `version: "2.0.0"`.

Client C# régénéré.

## 1.0.0 — 2026-08-03 (Phase 4)

Premier contrat versionné. Remplace l'API Flask non contractualisée.

- `GET /api/v1/health`, `POST /api/v1/detect-stenosis` uniquement. `/api/process-single`
  n'a aucun consommateur : abandonné, pas migré.
- `stenosis_heuristic_percent` reste l'heuristique en pixels, pas NASCET/ECST — nommé
  explicitement (`method: pixel_area_ratio_v1`), jamais `stenosis_percent` nu.

Rupture prévue, non encore faite à cette date : O2 ajoutera `nascet_percent` /
`ecst_percent` et retirera ou requalifiera `stenosis_heuristic_percent` — documenté ici le
jour où c'est fait, pas avant.
