# Changelog du contrat HTTP

Toute rupture de compatibilité de `openapi.yaml` est listée ici (règles de contrat dans
`README.md` : « toute rupture ⇒ nouvelle version d'URL + entrée dans ce fichier »).

## 2.2.0 — 2026-08-17 : le modèle change, et avec lui toutes les valeurs rendues

**Aucun changement de schéma.** Ce qui change sont les valeurs, et suffisamment pour qu'un
client ne puisse pas comparer un compte rendu d'avant à un compte rendu d'après.

- **Le service charge `carotide_detector_v3.h5`** à la place de v2. Mesuré sur 984 coupes de
  test jamais vues : Dice **0,027 → 0,741**. Le modèle hérité ne segmentait pas les carotides.
- **La paire de contours vient des deux côtés de la ligne médiane**, plus des deux plus
  grosses taches du masque. Une carotide et la jugulaire qui la flanque sont toutes deux plus
  grosses que la carotide d'en face, qui était donc écartée alors qu'elle était segmentée.
  Conséquence : **moins de côtés `null`**, et des `masks` qui montrent les deux vaisseaux.
  Le mode d'échec de 2.1.0 passe de 37,1 % à **4,3 %** des coupes.
- **Deux règles de plausibilité s'appliquent avant la mesure** : un contour de plus de 14 mm
  de diamètre équivalent n'est pas une carotide, et une lumière qu'aucune coupe voisine ne
  confirme est écartée. Toutes deux peuvent rendre un côté `null` là où un chiffre sortait
  auparavant — c'était un chiffre tiré d'autre chose qu'une carotide.
- **Le plancher de bruit est compté en mm², plus en pixels.** En pixels il valait 0,49 mm²
  sur un cadrage cervical et 9,7 mm² sur une coupe entière ramenée à la même grille, où il
  effaçait toute lésion au-delà de ~60 % de sténose. Effet : **des degrés plus élevés**, et
  plus honnêtes, sur les séries envoyées en pleine résolution.

Un client n'a rien à changer. Un compte rendu produit avant cette date porte des degrés
calculés sur une segmentation qui ne tenait pas.

**Ce qui reste faux, et qu'un client ne doit pas ignorer :** le produit sous-estime toujours
la sévérité. Confronté au registre opératoire, il ne place que 2 études sur 7 au seuil
chirurgical alors que les 7 patients ont été opérés. Voir `docs/MODEL.md`.

## 2.1.0 — 2026-08-16 : `left` et `right` désignent enfin les bons côtés

**Aucun changement de schéma** : ni champ, ni type, ni obligation ne bougent. Ce qui change
sont les **valeurs** de `left`, `right`, `areas_left_px2`, `areas_right_px2`,
`recommendation_left` et `recommendation_right`.

- **Les deux côtés étaient intervertis.** Les contours retenus étaient attribués par
  abscisse croissante, et le premier nommé `left`. Or en acquisition axiale l'indice de
  colonne croît **vers la gauche du patient** : le contour le plus à gauche de l'image est
  sa carotide **droite**. Le contrat disait déjà « Carotide gauche » — c'est le service qui
  ne le respectait pas.
- **Le côté vient désormais de la position par rapport à la ligne médiane**, jamais du rang.
  Conséquence : une coupe où le modèle ne trouve qu'un contour n'attribue plus ce contour à
  la gauche par défaut, et une coupe dont les deux contours sont du même côté du patient
  laisse l'autre côté à zéro.
- **Effet attendu : davantage de côtés `null`**, avec leur motif dans `warnings`. C'est le
  mode d'échec mesuré en #11 (43,7 % des coupes avec les deux contours du même côté), qui
  produisait jusqu'ici un NASCET calculé sur deux vaisseaux du même côté sans aucun signal.
  Un côté non mesurable est un résultat, un NASCET faux n'en est pas un.
- Un client n'a rien à changer. Un compte rendu produit avant cette date porte les côtés
  inversés.

Hypothèse posée dans le code : `ImageOrientationPatient = [1,0,0,0,1,0]`, vérifié sur
39 des 40 études mesurées du jeu de données (la 40ᵉ est une série sagittale de repérage).
Une acquisition d'orientation différente devrait transmettre la sienne avec la requête.

## 2.1.0 — 2026-08-11 : `masks` montre ce qui a été mesuré (#36)

**Aucun changement de schéma** : ni champ, ni type, ni obligation ne bougent. Ce qui change
est le **contenu** de `masks`.

- `masks` renvoie désormais le masque **réduit aux deux contours retenus par la mesure**,
  au lieu du masque brut du modèle. Les deux contours sont exactement ceux dont sortent
  `areas_left_px2` et `areas_right_px2`.
- Motif : le masque brut porte des dizaines de taches, et seules deux d'entre elles
  produisaient les chiffres — sans que rien ne dise lesquelles. Un clinicien voyait une
  image sans rapport lisible avec les mesures affichées, donc ne pouvait pas juger si le
  logiciel regardait les bons vaisseaux.
- Un client qui superposait `masks` à la coupe n'a rien à changer ; il affichera moins de
  taches, et celles qui comptent.

**Correction de mesure au passage, sans effet de contrat mais avec effet sur les valeurs :**
la sélection des deux contours prenait les deux **plus à gauche** au lieu des deux **plus
grands** (la docstring disait « largest », le code triait par abscisse). Sur un masque à
deux taches — le seul cas que couvraient les tests — les deux coïncident. Sur un masque
réel, le bruit situé à gauche des vaisseaux était mesuré à leur place.

## 2.1.0 — 2026-08-11 : `pixel_spacing_mm` redit ce qu'il décrit (#34)

**Aucun changement de schéma** : ni champ, ni type, ni obligation ne bougent, la version
d'URL et la version du contrat non plus. Ce qui change est la **définition** d'un champ
existant, donc les valeurs qu'un client correct doit y mettre.

- `pixel_spacing_mm` est l'échelle **des images envoyées**, en mm par pixel. Il ne coïncide
  avec le tag DICOM (0028,0030) que si les coupes partent à la résolution de la grille
  d'acquisition. Un client qui les redimensionne — `desktop` envoie du 256×256 depuis #7 —
  doit appliquer le même rapport au spacing, sans quoi les diamètres en mm sortent divisés
  par ce rapport. C'était le cas : facteur 2.
- `areas_{left,right}_px2` sont, explicitement, les aires des `masks` renvoyés à côté, pas
  celles des images envoyées. Valeurs inchangées, description précisée.
- **Les pourcentages NASCET et ECST ne bougent pas** : ce sont des rapports de diamètres, où
  toute échelle se simplifie. Seuls `d_stenosis_mm`, `d_distal_mm` et `d_bulb_mm` changent —
  ils doublent sur une série 512² analysée par `desktop`.

Client C# régénéré depuis ce contrat (`nswag run contracts/nswag.json`) : seuls les
commentaires de documentation diffèrent.

## 2.1.0 — 2026-08-08 (Objectif O3, MVP)

**Additif, aucune rupture** : l'URL reste `/api/v2/*`, tous les nouveaux champs d'entrée
sont optionnels et les nouveaux champs de sortie sont `nullable`. Un client 2.0.0 continue
de fonctionner sans modification.

- **Ajouté en sortie.** `recommendation_left` / `recommendation_right` : `text`,
  `rationale` (avec sa référence bibliographique), `rule_id`, `rules_version`,
  `disclaimer`. `null` quand la carotide correspondante n'est pas mesurable.
- **Ajouté en entrée, optionnel.** `symptomatic`, `patient_age_years`, `patient_sex`.
  Absents, ils ne sont **pas** remplacés par une valeur par défaut : aucune règle qui les
  contraint ne peut alors s'appliquer, et la sortie vaut `no-rule-matched` /
  « avis spécialisé requis ».
- La recommandation est dérivée du **seul** `nascet_percent`. Les seuils de la table sont
  des seuils NASCET ; y injecter ECST, systématiquement plus élevé, surclasserait la
  conduite d'un cran.
- **Non validé cliniquement.** Les seuils viennent de `backend/src/domain/rules.yaml`,
  squelette de travail à faire relire par un référent médical. `rules_version` est dans
  chaque sortie précisément pour qu'une décision passée reste rejouable après amendement.
- `GET /api/v2/health` renvoie `version: "2.1.0"`.

Client C# régénéré depuis ce contrat (`nswag run contracts/nswag.json`). Il est
consommé par `desktop/src/DeepBridge.Desktop` depuis le 2026-08-09.

## 2.0.0 — 2026-08-07 (Objectif O2)

Rupture de compatibilité : `/api/v1/*` est **remplacé** par `/api/v2/*`, pas doublé.
L'heuristique en pixels annoncée comme abandonnée ci-dessous l'est effectivement — la
maintenir en parallèle aurait été maintenir un pourcentage sans fondement clinique.
Aucun consommateur n'était câblé sur la V1 (`desktop/src/DeepBridge.Desktop` n'appelait encore aucun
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

Client C# régénéré depuis ce contrat (`nswag run contracts/nswag.json`).

## 1.0.0 — 2026-08-03 (Phase 4)

Premier contrat versionné. Remplace l'API Flask non contractualisée
(`StenoseDetection_U-Net/flask_api.py`, endpoints `/api/health`, `/api/detect-stenosis`,
`/api/process-single`).

- `GET /api/v1/health`, `POST /api/v1/detect-stenosis` uniquement. `/api/process-single`
  n'a aucun consommateur (`desktop/src/DeepBridge.Desktop` n'appelle encore aucun endpoint) : abandonné,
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
