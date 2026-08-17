# Le modèle de segmentation — ce qu'il est, d'où il vient, ce qu'il vaut

> Pendant de [`DATASET.md`](DATASET.md) : celui-ci décrit les données, celui-là le modèle qui
> les consomme. Aucune donnée patient ici non plus — des effectifs et des taux, jamais une
> image ni un identifiant.

Le modèle produit le masque de segmentation dont **tout** l'affichage dérive : les aires de
lumière par coupe donnent NASCET et ECST, qui donnent la conduite à tenir. Un masque faux
produit trois résultats faux sans le moindre signal d'erreur — les formules, elles, sont
testées et justes.

Ce document répond à l'issue #11. Il couvre deux modèles : **v3**, celui que le service
charge, et **v2**, celui dont on part et qui reste au dépôt comme témoin. Les chiffres
viennent de `backend/training/compare_models.py` et `backend/training/evaluate_model.py`,
tous deux rejouables sur la copie locale du dataset.

## Le modèle en service : `carotide_detector_v3.h5`

C'est celui que `backend/src/config.py` désigne par défaut (`AI_API_MODEL_PATH`). Il partage
l'architecture de v2 — encodeur 32/64/128/256, décodeur symétrique — parce que rien de mesuré
ne l'accusait : le modèle hérité a échoué faute de vérité terrain, pas faute de capacité.
Changer les deux à la fois n'aurait expliqué ni l'un ni l'autre.

| | |
|---|---|
| Entraîné sur | 47 études relues, **6 147 coupes** (validation 1 069, test 984) |
| Découpage | par `PatientID`, jamais par étude — 48 patients pour 50 études |
| Époques | arrêt à la 38e sur 40, meilleure époque **30** (`val_dice` 0,765) |
| Sélection | `val_dice_coefficient`, **pas** la perte — voir plus bas |
| Seuil de décision | 0,5 |

Mesuré sur les 984 coupes de test, issues de 7 patients que le modèle n'a jamais vus :

| | v2 | v3 |
|---|---|---|
| Dice | 0,027 | **0,741** |
| IoU | 0,017 | **0,664** |
| Lumières manquées | 512 / 984 | **29 / 984** |

Dans le pipeline de production, preset angio-carotides :

| | v2 | v3 |
|---|---|---|
| Deux contours bilatéraux | 25,0 % | **80,7 %** |
| Deux contours du même côté — **NASCET faux** | 37,1 % | **4,3 %** |
| Diamètre équivalent plausible | 41,7 % | **71,9 %** |

### Deux réglages qui ne sont pas des détails

**L'époque se choisit sur le Dice.** La lumière occupe **0,105 % des pixels** (une pour 947).
Avec une perte pondérée 70×, Dice et perte ne vont pas dans le même sens : à l'époque 2 le
Dice de validation doublait pendant que la perte montait. Sélectionner sur `val_loss` aurait
restitué les poids de la **pire** époque.

**`class_weight = 70` n'est pas un réglage extrême.** L'équilibrage exact vaudrait ~946 ; 70
en représente 7 %. Poids et seuil sont le même bouton — régler le seuil d'abord, c'est
gratuit, un réentraînement non.

### Ce que v3 ne sait pas faire

**Il ne mesure pas correctement une sténose serrée.** Confronté au registre opératoire, où
tous les patients ont été opérés donc avaient au moins une carotide serrée, seules **2 études
sur 7** atteignent le seuil chirurgical de 70 %. La cause est en amont du modèle : les
annotations dont il a appris **ne peuvent pas exprimer plus de 50 % de NASCET** — le
garde-fou de propagation s'arrêtait à un quart de l'aire d'amorce, soit la moitié du
diamètre. Mesuré : 49,0 % maximum sur 67 carotides annotées.

**Un v4 entraîné sur les annotations actuelles apprendrait exactement la même chose.** Vingt
réglages de la propagation ont été balayés sans qu'aucun n'atteigne 50 % ; le détail des
pistes essayées et écartées est dans [`HISTORY.md`](HISTORY.md) (2026-08-17).

Enfin, **7 patients de test**, c'est peu : l'intervalle de confiance sur 0,741 est large.

---

## Le modèle hérité : `carotide_detector_v2.h5`

Tout ce qui suit décrit d'où l'on part. Ce fichier reste versionné : c'est le témoin qui rend
la comparaison ci-dessus reproductible.

### Ce que le fichier de poids déclare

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

### `training/train_unet.ipynb` : le notebook ne contenait aucun entraînement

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

Ce qui remplace le notebook : **`backend/training/`**, un dossier qui tient enfin ce que son
nom annonce. Il réunit tout ce qui touche au modèle hors du service — `dicom_series.py`
(accès au dataset), `evaluate_model.py` (la mesure ci-dessous), `annotate.py` et `review.py`
(l'étiquetage). `backend/tools/` garde ce qui ne concerne pas le modèle : la mesure du
registre clinique.

La règle reste celle de `dataset-linkage.py` : des scripts hors service, rejouables, qui ne
sortent que des agrégats et alimentent un document.

### Fiabilité mesurée

#### Pourquoi ni Dice ni IoU

> **Cette impasse a depuis été levée.** La campagne d'annotation a produit la vérité terrain
> qui manquait, et v2 a fini par être mesuré dessus : **Dice 0,027**. Ce qui suit décrit ce
> qu'on pouvait mesurer avant, et pourquoi ces propriétés structurelles restent utiles —
> elles portent sur le pipeline entier, pas sur le seul masque.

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

#### L'échantillon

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

#### Ce que montrent les masques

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

### Conséquence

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

## Le ré-entraînement : produire la vérité terrain qui manque

Le ré-entraînement bute sur une seule chose — **il n'existe aucun masque de référence**, et
ceux du modèle hérité sont perdus. Annoter 138 008 coupes à la main est hors de portée ;
annoter deux points par étude ne l'est pas.

### L'idée : une carotide est un tube

Entre deux coupes de 0,625 mm, une lumière carotidienne bouge de moins d'un millimètre. Un
opérateur marque donc les deux lumières **une fois**, sur une coupe cervicale, et
`backend/training/annotate.py` les suit vers le haut et vers le bas. Deux clics rendent
quelques dizaines à quelques centaines de coupes étiquetées.

La sélection est locale et contrainte : composante connexe dans la bande de densité de la
lumière contrastée, cherchée dans un rayon de 5 mm autour du centroïde précédent.

### La propagation s'arrête plutôt que de deviner

C'est la règle qui rend l'étiquetage utilisable. Cinq garde-fous, et leur violation met fin
au suivi de ce côté-là, avec la raison écrite dans le manifeste :

| Garde-fou | Valeur | Ce qu'il empêche |
|---|---|---|
| Densité de la lumière | 150 à 600 HU | Prendre l'os, une calcification ou du tissu mou |
| Aire de section | 2 à 80 mm² | Prendre une trachée ou un grain de bruit |
| Aire vs coupe précédente | × 3 au plus | Sauter sur une structure voisine |
| Aire vs amorce | × 4 au plus | La dérive lente, qui ne casse aucun pas isolé |
| Forme | rapport d'axes ≥ 0,35, remplissage ≥ 0,40 | Suivre une paroi ou un croissant |

Les deux derniers ne sont pas décoratifs : sans eux, le suivi a réellement glissé sur le
**voile du palais**, en grossissant de 10 % par coupe — chaque pas passait sous le seuil, et
vingt coupes plus loin le masque n'était plus un vaisseau. C'est exactement le mode de
défaillance qui produit un jeu d'entraînement empoisonné sans que personne le voie.

Le plancher d'aire à 2 mm² est un choix métier, pas un réglage : **une sténose serrée donne
une petite lumière**, et c'est précisément ce que le produit mesure. Un plancher à 5 mm²
écartait une lumière de 2,5 mm — une sténose à 80 % — et le suivi se rabattait alors sur le
vaisseau voisin.

### Pourquoi l'amorce n'est pas automatique — deux tentatives, deux échecs

L'amorçage sans clic a été tenté, parce qu'il aurait supprimé la campagne d'annotation *et*
rendu le U-Net inutile. Il ne marche pas, et la raison est instructive.

**Première tentative — la symétrie.** Chercher la paire de lumières rondes, de calibre
comparable, placée en miroir de part et d'autre de la ligne médiane. Sur 10 études, 9 paires
trouvées, et **presque toutes fausses** : ce sont les **artères vertébrales**. Elles sont
logées dans les foramens transverses, à position osseuse fixe — donc bien plus symétriques
que les carotides, qui serpentent.

**Seconde tentative — la contrainte antérieure.** Les vertébrales longent le corps vertébral,
les carotides passent nettement devant. Ajouter « au moins 5 mm en avant du corps vertébral »
fait tomber le taux à 7/10, sans lever le doute sur les paires retenues.

**Conclusion : la géométrie ne distingue pas une carotide d'une vertébrale.** C'est
exactement le mur sur lequel bute le U-Net (§ modes d'échec) — deux méthodes très
différentes, la même confusion anatomique.

L'amorce automatique est donc conservée comme **proposition**, jamais comme vérité :
`annotate.py` la pré-affiche, l'opérateur valide d'une touche ou corrige d'un clic, et le
manifeste enregistre lequel des deux s'est produit (`seeds_from_proposal`). C'est le seul
endroit de la chaîne où un jugement humain est irremplaçable, et il coûte deux clics.

### Aucun masque non relu n'entre dans l'entraînement

`annotate.py` écrit `reviewed: false` dans le manifeste. Seul `review.py` le passe à `true`,
après que l'opérateur a parcouru les planches de contact et écarté les coupes douteuses. La
construction du jeu d'entraînement refusera toute étude non relue.

C'est **la** différence avec l'étiquetage qui a produit le modèle actuel : la propagation est
une hypothèse de machine tant qu'un humain ne l'a pas regardée.

### La chaîne complète

`dataset.py` assemble les études relues, **découpées par patient et jamais par coupe** :
deux coupes adjacentes du même patient sont quasi identiques, les répartir des deux côtés
du split fabriquerait un score de validation flatteur et faux.

Il applique une seconde règle, découverte à la relecture : **une coupe n'entre que si les
deux carotides y sont étiquetées**. La propagation s'arrête rarement au même niveau des deux
côtés ; garder une coupe à moitié étiquetée apprendrait au modèle que la carotide non
masquée est du fond — un faux négatif enseigné, sur l'objet même qu'il doit trouver. Sur
l'étude d'essai la plus longue, cette règle ramène 285 coupes propagées à 103 utilisables.

`train.py` reconstruit l'architecture héritée (32/64/128/256, décodeur symétrique) — rien
dans la mesure ne l'accuse : le modèle hérité a échoué faute de vérité terrain, pas faute de
capacité. Changer les deux à la fois n'expliquerait ni l'un ni l'autre.

**Le jeu de test est noté une fois, à la fin.** Dice et IoU sur des études jamais vues sont
le chiffre que l'issue #11 réclamait sans pouvoir le calculer. S'y ajuster transformerait la
dernière mesure honnête en une mesure flatteuse de plus.

### Ce qui reste à faire

La campagne a été menée : 47 études relues, 8 200 coupes bilatérales, et v3 en est sorti. Ce
qui reste tient en trois points, du plus bloquant au moins.

- **Refaire la campagne avant d'envisager un v4.** Les annotations produites plafonnent à
  50 % de NASCET par construction, donc aucun modèle qui en apprend ne peut rapporter une
  sténose opérable. Le garde-fou fautif est corrigé, mais tant que la propagation n'a pas été
  rejouée, le plafond tient. Et le correctif seul ne suffira pas : vingt réglages balayés
  n'ont jamais dépassé 22,7 % — le verrou est la **méthode** d'annotation, suivi d'une
  composante connexe coupe à coupe depuis une amorce unique.
- **Faire valider un échantillon de masques par un référent médical.** Ce point n'est pas une
  précaution de forme : les deux tentatives d'amorçage automatique ont montré que la
  distinction carotide / artère vertébrale ne se déduit pas de la géométrie. Un jeu
  d'entraînement amorcé sur les vertébrales apprendrait au modèle à se tromper avec
  constance — le défaut exact qu'on répare. Personne dans l'équipe n'est radiologue ; cette
  validation ne peut pas être faite en interne.
- **Le jeu reste biaisé vers les anatomies faciles.** Les études qu'on n'a pas su annoter
  avec certitude (patient tourné, amas artère / veine / branche externe) ont été écartées.
  Les écarter plutôt que deviner est cohérent avec le reste de la chaîne, mais cela se dit :
  à corriger par un annotateur compétent, pas par un seuil.

## Rejouer la mesure

```
backend/.venv/Scripts/pip install pydicom

backend/.venv/Scripts/python backend/training/annotate.py --study 0 --seed-slice 265
backend/.venv/Scripts/python backend/training/screen_annotations.py
backend/.venv/Scripts/python backend/training/review.py --study 0
backend/.venv/Scripts/python backend/training/review.py --study 0 --reject 245,246 --approve
backend/.venv/Scripts/python backend/training/dataset.py
backend/.venv/Scripts/python backend/training/train.py --epochs 40

backend/.venv/Scripts/python backend/training/compare_models.py
backend/.venv/Scripts/python backend/training/evaluate_model.py --studies 24 --slices 20
backend/.venv/Scripts/python backend/training/evaluate_model.py --nascet --studies 10
```

Les deux derniers sont les mesures : `compare_models.py` donne Dice et IoU de chaque modèle
sur le même jeu de test, seuil balayé **sur la validation** ; `evaluate_model.py` mesure les
propriétés structurelles à travers le pipeline de production, et avec `--nascet` confronte les
degrés produits au registre opératoire. `evaluate_model.py` prend par défaut le modèle que le
service charge, pour qu'il ne mesure jamais autre chose que ce qui tourne.

Sans interface graphique, `annotate.py --study N --candidates` numérote les lumières de la
coupe d'amorce et rend leur aire **et leur densité** ; `--pick i,j` en désigne deux. La
densité est le discriminant qui manquait : ces acquisitions sont en phase artérielle, la
carotide est opacifiée et la jugulaire voisine ne l'est pas encore. Ni la forme ni la
symétrie ne séparent les deux, une médiane de 300 HU contre 180 HU le fait.

Chacun des trois outils porte un `--self-check` qui vérifie sa logique sans dataset.

`--dump <dossier>` (évaluation), les masques et les planches de relecture **contiennent des
images patient** : ils vont dans `data/`, qui n'est jamais commité, et nulle part ailleurs.
