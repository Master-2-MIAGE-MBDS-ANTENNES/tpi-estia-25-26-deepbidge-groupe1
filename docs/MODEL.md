# Le U-Net hérité — ce qu'il est, d'où il vient, ce qu'il vaut

> Pendant de [`DATASET.md`](DATASET.md) : celui-ci décrit les données, celui-là le modèle qui
> les consomme. Aucune donnée patient ici non plus — des effectifs et des taux, jamais une
> image ni un identifiant.

`backend/models/carotide_detector_v2.h5` produit le masque de segmentation dont **tout**
l'affichage dérive : les aires de lumière par coupe donnent NASCET et ECST, qui donnent la
conduite à tenir. Un masque faux produit trois résultats faux sans le moindre signal
d'erreur — les formules, elles, sont testées et justes.

Ce document répond à l'issue #11. Les chiffres viennent de `backend/tools/model-eval.py`,
rejouable sur la copie locale du dataset.

## Ce que le fichier de poids déclare

Lu directement dans les attributs HDF5 du `.h5`, seule source de vérité disponible :

| Propriété | Valeur |
|---|---|
| Format | Keras 2.15.0, `Functional` |
| Entrée | `(None, 256, 256, 1)` — niveaux de gris, 256×256 |
| Sortie | `Conv2D` 1 filtre, activation `sigmoid` — masque binaire après seuil |
| Profondeur | 32 couches : encodeur 32→64→128→256, décodeur symétrique avec `Concatenate` |
| Perte | `weighted_binary_crossentropy` |
| Métriques | `binary_accuracy`, `dice_coefficient`, `IoU` (`target_class_ids=[1]`) |
| Optimiseur | `Adam`, `learning_rate = 1e-4` |
| Poids d'optimiseur | **présents** dans le fichier |

Deux de ces lignes tranchent la question posée par Gregory Galli — approche supervisée ou
non supervisée ?

1. La perte est une **entropie croisée binaire pondérée**. Elle se calcule contre un
   `y_true`, c'est-à-dire contre des **masques annotés**. Une approche non supervisée
   n'aurait pas cette perte.
2. Les **poids de l'optimiseur** sont sérialisés dans le fichier. Keras ne les écrit
   qu'après un `fit()` réel : le modèle n'est pas un squelette initialisé, il a bien été
   entraîné.

**Verdict : le modèle hérité est supervisé, entraîné sur des masques annotés.** Ce que le
dépôt ne dit nulle part, en revanche : **quelles** annotations, sur **quelles** images, avec
**quel** découpage train/val/test. Ces trois inconnues restent entières, et aucune trace
n'en subsiste — voir la section suivante.

## `training/train_unet.ipynb` : le notebook ne contenait aucun entraînement

Le seul artefact censé documenter l'entraînement était ce notebook. Ses 9 cellules ont été
relues une à une. Il **ne contient ni chargement de données, ni annotation, ni découpage,
ni `model.fit`** — rien de ce que son nom promet. Ce qu'il contenait réellement :

| Cellules | Contenu | Où ce code vit aujourd'hui |
|---|---|---|
| 1, 2, 4 | `weighted_binary_crossentropy`, `dice_coefficient`, chargement du `.h5` | `backend/src/infrastructure/ml/model.py` |
| 6 | Extraction des deux contours, gauche/droite | `backend/src/infrastructure/ml/postprocess.py` |
| 7, 8 | Sténose « moyenne pondérée » sur les aires | `backend/src/domain/stenosis.py` (NASCET/ECST) |

Chaque partie est donc **déjà dans le service, en mieux**. Le tri gauche/droite de la
cellule 6 trie les contours par abscisse seule (`shapes.sort(key=lambda s: s["cx"])`) : c'est
exactement le défaut corrigé par #46, qui mesurait deux taches du même côté du patient.
Quant à la formule de sténose du notebook — moyenne sur toutes les coupes de
`1 - sqrt(A_i / A_max)` — elle n'a aucun fondement clinique : NASCET compare **un** diamètre
sténosé à **un** diamètre de référence, pas une moyenne de série.

**Le notebook a donc été supprimé** (`backend/training/` avec lui). Il ne documentait pas
l'entraînement et dupliquait, dans une version fautive, du code testé ailleurs. Le garder
revenait à maintenir une seconde implémentation du calcul métier, hors des tests et hors de
l'architecture en couches.

Ce qui remplace le notebook : `backend/tools/model-eval.py`, à côté de
`tools/dataset-linkage.py` — même convention, un script hors service, rejouable, qui ne sort
que des agrégats et alimente ce document.

## Fiabilité mesurée

### Pourquoi ni Dice ni IoU

Les deux métriques demandent une vérité terrain. **Le dataset CHU Nice n'en contient
aucune** : ni masque de segmentation, ni contour tracé, ni degré de sténose (cf. `DATASET.md`,
« Ce qui n'existe pas dans le tableur »). Annoter quelques dizaines de coupes demanderait un
radiologue, pas un script.

À défaut, `model-eval.py` mesure des **propriétés structurelles** que le masque doit
respecter, et dont la violation casse le NASCET en aval :

- **Bilatéralité** — les deux contours retenus encadrent la ligne médiane, un de chaque
  côté. C'est l'hypothèse que fait `extract_carotid_areas` quand il les nomme « gauche » et
  « droite ». Une carotide n'étant jamais médiane, un contour à moins de 10 px de l'axe ne
  compte pas comme un côté.
- **Plausibilité du calibre** — le diamètre équivalent, converti en millimètres par
  `PixelSpacing`, doit tomber dans une fourchette anatomique. La carotide interne mesure
  4 à 7 mm ; la fourchette retenue, 3 à 9 mm, est délibérément large.
- **Détection** — combien de coupes rendent deux contours, un seul, ou aucun.

### L'échantillon

**19 études, 380 coupes, 3 fenêtrages — soit 1 140 inférences.** Mesures du 2026-08-12.

Les études sont prises à pas constant dans les 150 dossiers du dataset, et non les 19
premières : des dossiers consécutifs partagent un lot d'export. 5 études tirées ont été
écartées faute de série TSA. Dans chaque série, la **plage cervicale est celle que le produit
analyse** — la détection de `NeckDetectionService` est portée dans l'outil avec ses seuils
calibrés, sans quoi la mesure porterait sur des coupes intracrâniennes ou thoraciques que le
client n'envoie jamais. 20 coupes réparties sur cette plage.

| | Angio (300/120) | Tissus mous (350/70) | Contraste std (400/50) |
|---|---|---|---|
| Deux contours rendus | 73,4 % | 92,6 % | 92,4 % |
| **dont bilatéraux** | **29,7 %** | **46,3 %** | **50,0 %** |
| **dont du même côté** | **43,7 %** | **46,3 %** | **42,4 %** |
| Un seul contour | 19,5 % | 6,6 % | 6,6 % |
| Aucun contour | 7,1 % | 0,8 % | 1,1 % |
| Diamètre équivalent médian | 10,21 mm | 11,98 mm | 12,27 mm |
| Diamètre dans [3, 9] mm | 30,7 % | 22,1 % | 19,0 % |

Trois lectures, dans l'ordre de gravité :

1. **Le côté est faux quatre fois sur dix.** Sur le préréglage angiographique — celui conçu
   pour les carotides — 43,7 % des coupes rendent deux contours **du même côté du patient**.
   `extract_carotid_areas` les nomme malgré tout « gauche » et « droite », et NASCET est
   calculé dessus. C'est exactement le cas que l'issue #11 désignait comme celui qui casse
   tout en aval, et il est majoritaire face aux 29,7 % de coupes correctement bilatérales.
2. **Le calibre n'est pas celui d'une lumière carotidienne.** La médiane du diamètre
   équivalent est de 10 à 12 mm selon le fenêtrage, contre 4 à 7 mm pour une carotide
   interne. Moins d'un contour sur trois tombe dans la fourchette large de 3 à 9 mm. Un
   contour deux à trois fois trop large en diamètre est huit fois trop grand en aire : ce
   n'est pas une lumière un peu débordante, c'est autre chose.
3. **Le fenêtrage change tout.** Passer de l'angiographie au contraste standard fait varier
   la bilatéralité de 29,7 % à 50,0 %. Le réglage d'affichage n'est pas censé décider de
   l'anatomie : un modèle qui dépend à ce point du contraste d'entrée segmente des niveaux
   de gris, pas des vaisseaux.

### Ce que montrent les masques

Revue visuelle d'un échantillon **pré-spécifié** — une coupe à mi-plage cervicale par étude,
la même position relative pour toutes, pour ne pas choisir les images après coup. **n = 18**,
préréglage angiographique, classement correct / partiel / faux :

| Classement | Effectif |
|---|---|
| Correct — deux contours sur les deux carotides | **2 / 18** |
| Partiel — un côté juste, l'autre faux ou absent | **4 / 18** |
| Faux — aucun contour sur une carotide | **12 / 18** |

Les erreurs ne sont pas du bruit dispersé : ce sont quatre familles répétées.

- **Le corps vertébral et le canal médullaire**, sur la ligne médiane, sont le contour le
  plus fréquemment retenu. Étant souvent la plus grande tache du masque, ils gagnent le tri
  par aire de `select_carotid_contours`.
- **Les artefacts dentaires métalliques** produisent des traînées très brillantes que le
  modèle segmente franchement. Sur ces coupes — fréquentes en angioscanner cervical — les
  deux contours retenus sont deux artefacts.
- **Les artères vertébrales** sont prises pour les carotides. Mêmes vaisseaux ronds et
  contrastés, simplement plus proches de la ligne médiane, dans les foramens transverses.
  Ce cas est le plus traître : le masque *paraît* bilatéral et plausible, mais NASCET est
  calculé sur les mauvais vaisseaux.
- **Les coupes sans détection** existent aussi, carotides pourtant visibles à l'œil.

Le dénominateur commun : le modèle segmente **ce qui est brillant**, sans aucun a priori
anatomique. Le dépôt le savait déjà qualitativement — `postprocess.py` note qu'« un masque
réel ne porte pas deux taches mais des dizaines », et #46 a dû remplacer le tri par abscisse
par un tri par aire pour écarter le bruit. Ce document ne fait qu'en donner l'ampleur : le
tri par aire écarte le bruit, il ne le remplace pas par les bonnes structures.

## Conséquence

**Les pourcentages NASCET et ECST affichés ne sont pas exploitables en l'état.** Ce n'est pas
une réserve de principe sur un prototype académique, c'est la conclusion d'une mesure : sur
le fenêtrage dédié aux carotides, moins d'une coupe sur trois fournit une paire correctement
latéralisée, et le calibre segmenté n'est pas celui d'une lumière artérielle.

Trois conséquences concrètes :

1. **Un ré-entraînement est nécessaire.** Ce n'est pas une affaire de seuil ni de
   post-traitement : aucun réglage de `select_carotid_contours` ne peut retrouver une
   carotide que le masque n'a pas segmentée, ni écarter un corps vertébral qui est
   légitimement la plus grande tache. La correction est en amont.
2. **L'apprentissage supervisé demande un outil d'étiquetage**, qui n'existe pas dans le
   dépôt et fait l'objet d'une issue séparée. Le constat de Gregory Galli est confirmé par
   les faits : le modèle hérité *est* supervisé, mais ses annotations ont disparu, donc rien
   ne permet de reprendre son entraînement — il faut ré-annoter.
3. **Aucun modèle en aval ne peut s'entraîner sur ces mesures.** L'erreur de segmentation
   s'ajouterait au bruit de l'issue opératoire, sur un dataset qui ne permettait déjà pas
   d'apprendre la recommandation (`DATASET.md`).

Ce qui **reste vrai** : les formules NASCET/ECST et la table de règles sont testées et
justes. Le défaut est entièrement dans la mesure qui les alimente. Le jour où le masque sera
fiable, rien en aval n'est à refaire.

## Rejouer la mesure

```
backend/.venv/Scripts/pip install pydicom
backend/.venv/Scripts/python backend/tools/model-eval.py --studies 24 --slices 20
backend/.venv/Scripts/python backend/tools/model-eval.py --self-check
```

`--dump <dossier>` écrit les overlays de revue visuelle. **Ils contiennent des images
patient** : les écrire dans `data/`, qui n'est jamais commité, et nulle part ailleurs.
