# Rapport académique — Conception et amélioration du visualiseur DICOM 3D DeepBridge

**Projet :** DeepBridge  
**Composant étudié :** application de bureau C# / Avalonia  
**Date de l’état décrit :** 27 août 2026  
**Statut :** prototype de visualisation et de recherche, non destiné au diagnostic clinique

## Résumé

DeepBridge est une application de visualisation de séries DICOM associée à une API distante
d’analyse carotidienne. La vue bidimensionnelle permettait déjà de parcourir les coupes,
d’appliquer un fenêtrage radiologique et d’afficher les masques retournés par le service.
La vue tridimensionnelle initiale était cependant limitée à un nuage de points carrés en
niveaux de gris. Elle autorisait la rotation et le zoom, mais ne proposait ni déplacement
latéral de la caméra, ni transfert fondé sur les unités Hounsfield, ni représentation
carotidienne 3D, ni outil de coupe spatiale.

Le travail présenté dans ce rapport transforme cet aperçu en un outil d’exploration
volumique interactif. Les pixels DICOM sont convertis en valeurs Hounsfield physiques,
positionnés dans l’espace patient, puis rendus sous forme de sprites circulaires simulant
des sphères. Les réglages de palette, d’opacité, de fenêtre HU, de plage de coupes et de plan
de coupe sont exécutés sur le processeur graphique. Une couche cyan distincte représente les
masques carotidiens réellement fournis par l’API. Un plan arbitraire peut être paramétré en
3D ou défini par une ligne tracée sur une coupe 2D. Trois profils permettent enfin
d’arbitrer entre fluidité, consommation mémoire et densité spatiale.

L’architecture conserve la séparation entre calcul DICOM, présentation MVVM et rendu
OpenGL. Aucun changement du contrat de l’API distante n’a été nécessaire. La validation
automatisée actuelle comprend 148 tests réussis et une compilation Release sans
avertissement. Les limites principales restent celles d’un rendu par points translucides :
absence de composition volumique exacte, coût mémoire élevé en qualité maximale,
segmentation carotidienne partielle et dépendance au matériel graphique.

**Mots-clés :** DICOM, unités Hounsfield, visualisation médicale, point cloud, OpenGL,
Avalonia, segmentation carotidienne, plan de coupe, GPU, C#.

---

## 1. Introduction

### 1.1. Contexte

Une série de tomodensitométrie n’est pas une simple succession d’images indépendantes.
Chaque fichier DICOM contient une matrice de pixels, mais également les informations
nécessaires pour interpréter leur valeur et leur position : représentation signée ou non
signée, pente et ordonnée de remise à l’échelle, espacement physique, orientation et
position dans le repère du patient.

DeepBridge exploite ces séries dans deux objectifs complémentaires :

1. permettre à l’utilisateur d’examiner les coupes dans une vue 2D ;
2. transmettre une sélection d’images à une API distante afin d’obtenir une analyse et des
   masques carotidiens.

La vue 3D ne remplace ni l’analyse distante ni la lecture clinique. Elle fournit une
représentation spatiale facilitant la compréhension de la série, de la zone carotidienne et
des structures susceptibles de gêner l’observation, notamment le support de tête.

### 1.2. Problématique

La difficulté ne consistait pas uniquement à afficher davantage de points. Une
représentation médicale cohérente devait répondre simultanément aux questions suivantes :

- comment préserver les densités physiques au lieu de figer un niveau de gris ;
- comment reconstruire correctement les positions à partir de la géométrie DICOM ;
- comment assurer une interaction fluide malgré plusieurs millions de voxels ;
- comment superposer les masques de l’API sans inventer de segmentation ;
- comment retirer une partie du volume par une plage ou un plan spatial ;
- comment relier un geste réalisé en 2D à une opération de coupe 3D ;
- comment offrir plusieurs niveaux de qualité sans rendre l’application inutilisable sur
  une machine moins puissante.

### 1.3. Objectifs

Les objectifs fonctionnels retenus ont été les suivants :

- donner une apparence spatiale aux points par des sprites circulaires et ombrés ;
- conserver et exploiter les unités Hounsfield ;
- rendre les palettes 2D et 3D indépendantes ;
- ajouter le déplacement du point de vue en plus de l’orbite et du zoom ;
- reconstruire les carotides à partir des masques disponibles ;
- découper instantanément le volume par indices de coupes ;
- définir un plan de coupe numérique dans l’espace patient ;
- construire le même plan à partir d’une ligne tracée sur une image 2D ;
- proposer des profils de performances compréhensibles ;
- préserver le contrat de l’API et les images qui lui sont envoyées.

---

## 2. État initial du visualiseur

Avant les améliorations, la vue 3D était un aperçu technique reposant sur un nuage de
points. Chaque point correspondait à un pixel échantillonné et était affiché sous la forme
d’un carré d’environ 2,5 pixels. Sa couleur provenait d’une intensité déjà fenêtrée en
niveaux de gris.

Cette première version possédait trois qualités utiles :

- une construction relativement simple ;
- un budget adaptatif empêchant les séries volumineuses de saturer immédiatement la
  mémoire ;
- une navigation orbitale avec rotation et zoom.

Elle présentait néanmoins plusieurs limites structurelles :

- la valeur HU originale était perdue après fenêtrage ;
- les points carrés donnaient un aspect plat et discontinu ;
- la caméra ne pouvait pas déplacer sa cible ;
- la palette 3D n’était pas indépendante ;
- les masques carotidiens restaient limités à la vue 2D ;
- la plage de coupes était liée à l’analyse ;
- aucun plan de coupe n’était disponible ;
- le support de tête ne pouvait pas être exclu par un geste effectué sur une coupe ;
- le réglage de densité reposait sur une constante interne, sans choix utilisateur.

Le travail réalisé constitue donc une évolution progressive du modèle existant, et non le
remplacement complet par un moteur de lancer de rayons.

---

## 3. Contraintes et choix de conception

### 3.1. Contraintes techniques

Le développement devait rester compatible avec l’application existante :

- langage C# et cible .NET 10 ;
- interface multiplateforme Avalonia ;
- rendu intégré à un contrôle OpenGL Avalonia ;
- shaders compatibles avec le profil graphique disponible ;
- conservation de l’architecture MVVM ;
- absence de dépendance graphique dans la bibliothèque de calcul DICOM ;
- maintien du backend et de `contracts/openapi.yaml` ;
- construction asynchrone afin de ne pas bloquer l’interface.

### 3.2. Choix d’un rendu par points

Trois familles d’approches pouvaient être envisagées :

| Approche | Avantages | Inconvénients |
|---|---|---|
| Maillage surfacique | Surface nette, profondeur classique | Nécessite une extraction d’isosurface et dépend fortement d’un seuil |
| Lancer de rayons volumique | Composition volumique plus fidèle, interpolation | Pipeline plus complexe, textures 3D et contraintes GPU supplémentaires |
| Nuage de points | Réutilise l’existant, réglages simples dans les shaders | Transparence approximative et densité dépendante de l’échantillonnage |

Le nuage de points a été conservé pour limiter le risque d’intégration et maintenir la
compatibilité avec le moteur existant. Le terme « sphère » employé dans l’interface désigne
un **point sprite** : un carré généré par OpenGL, dont le fragment shader masque les coins
et simule un relief sphérique. Il ne s’agit pas d’une géométrie composée de triangles.

### 3.3. Séparation des responsabilités

La solution est organisée selon trois niveaux :

- **DeepBridge.Dicom** : conversion HU, géométrie patient, échantillonnage, masques et plans ;
- **DeepBridge.Desktop / ViewModels** : état de l’interface, commandes, annulation et profils ;
- **DeepBridge.Desktop / Rendering** : interaction caméra, tampons OpenGL et shaders.

Cette séparation permet de tester la reconstruction sans créer de fenêtre ni de contexte
graphique.

---

## 4. Outils, bibliothèques et techniques

| Élément | Version ou rôle |
|---|---|
| C# / .NET | .NET 10, types nullables activés |
| Avalonia | 12.1.1, interface, contrôles et liaison compilée |
| Avalonia OpenGL | `OpenGlControlBase`, gestion du contexte et des appels GL |
| GLSL | vertex shader et fragment shader intégrés au contrôle |
| System.Numerics | vecteurs, matrices, produits vectoriels et caméra |
| CommunityToolkit.Mvvm | 8.4.2, propriétés observables et commandes |
| EvilDICOM | 3.0.8998.340, lecture confinée à l’infrastructure Desktop |
| xUnit | 2.9.3, tests unitaires |
| Microsoft.NET.Test.Sdk | 18.8.1 |
| coverlet.collector | 10.0.1, instrumentation de couverture |
| Git / CI | suivi des changements et compilation Release avec avertissements traités comme erreurs |

La bibliothèque `DeepBridge.Dicom` ne référence ni Avalonia, ni OpenGL, ni client HTTP.
Cette contrainte est matérialisée dans son projet, qui ne dépend que de la bibliothèque
standard. Le calcul géométrique reste ainsi utilisable en mode headless et facilement
testable.

---

## 5. Architecture et circulation des données

Le flux principal peut être résumé ainsi :

```text
Fichiers DICOM
    │
    ├── métadonnées + pixels 16 bits
    │          │
    │          ▼
    │   DicomWindowRenderer ──► valeurs HU physiques
    │          │
    │          ▼
    │   VolumePointCloudBuilder ──► positions, HU, indices de coupe
    │          ▲                              │
    │          │                              ▼
API distante ──► masques PNG ──► VolumeMask  VolumePointCloud
                                               │
                                               ▼
                                      Volume3DViewModel
                                               │
                                               ▼
                                     Volume3DControl / GPU
```

Les images envoyées à l’API suivent leur pipeline 2D existant. Les palettes et réglages HU
de la vue 3D ne réécrivent pas ces images et ne déclenchent pas de nouvelle analyse.

Le type `VolumePointCloud` regroupe :

- les positions XYZ de l’anatomie ;
- l’intensité historique normalisée ;
- les valeurs HU physiques ;
- l’indice de coupe source de chaque point ;
- les positions et indices des points carotidiens ;
- le pas d’échantillonnage effectivement utilisé ;
- la transformation entre espace patient et espace de rendu.

---

## 6. Conversion des pixels en unités Hounsfield

### 6.1. Décodage de la valeur stockée

La version actuelle accepte des buffers DICOM complets alloués sur 16 bits. La valeur utile
peut cependant occuper moins de 16 bits. Un masque construit depuis `BitsStored` supprime
les bits non significatifs.

Lorsque `PixelRepresentation = 1`, la valeur est signée. L’extension de signe est
reconstruite à partir de la limite :

```text
limite signée = 2^(BitsStored - 1)
étendue signée = 2^BitsStored
```

Une valeur stockée supérieure ou égale à la limite est diminuée de l’étendue signée.

### 6.2. Remise à l’échelle

La densité physique est ensuite calculée par :

```text
HU = RescaleSlope × valeur_stockée + RescaleIntercept
```

Contrairement à la première version, ce tableau de nombres flottants est conservé jusqu’au
GPU. Le fenêtrage n’est plus irréversible.

### 6.3. Transfert d’affichage

Le vertex shader transmet la valeur HU au fragment shader. Pour un centre (C), une largeur
(W) et une valeur (h), une rampe lissée produit :

```text
bas = C - W / 2
t = smoothstep(bas, bas + W, h)
alpha = t × opacité_globale × atténuation_du_bord
```

La valeur (t) sélectionne ensuite une couleur dans l’une des palettes 3D Os, Niveaux de
gris, Angiographie ou Thermique. La vue 2D propose séparément Niveaux de gris, Niveaux
inverses et Fer chaud. Modifier l’un de ces choix ne modifie ni l’autre vue, ni les octets
d’image transmis à l’API.

---

## 7. Reconstruction géométrique

### 7.1. Repère DICOM

Le repère patient DICOM suit la convention LPS :

- X positif vers la gauche du patient ;
- Y positif vers l’arrière du patient ;
- Z positif vers le haut du patient.

Pour une origine (O), un vecteur de ligne (R), un vecteur de colonne (C), un
espacement de colonne (Delta_c), un espacement de ligne (Delta_r), une ligne (i) et
une colonne (j), la position physique est :

```text
P(i,j) = O + j × Δc × R + i × Δr × C
```

Les données proviennent respectivement de `ImagePositionPatient`,
`ImageOrientationPatient` et `PixelSpacing`.

### 7.2. Passage au repère de rendu

Afin d’afficher le patient verticalement et de préserver la latéralité, la transformation
utilisée est :

```text
X_rendu = gauche
Y_rendu = supérieur
Z_rendu = -postérieur
```

L’échange d’axes est accompagné d’une inversion pour éviter une symétrie involontaire. Ce
point est essentiel dans une application carotidienne, où la gauche et la droite ne sont pas
interchangeables.

### 7.3. Normalisation

Les bornes du volume sont calculées dans l’espace patient transformé. Si (c) est le centre
de la boîte englobante et (d) la longueur de son plus grand côté :

```text
P_normalisé = (P - c) / d
```

Une seule valeur (d) est utilisée sur les trois axes. Les proportions physiques sont donc
préservées. La transformation inverse conserve également le nombre de millimètres
correspondant à une unité de rendu, nécessaire au décalage du plan de coupe.

### 7.4. Géométrie de secours

Lorsque les balises de position ou d’orientation sont absentes, les coupes sont empilées par
indice à l’aide de l’épaisseur déclarée. Ce secours est acceptable pour une série axiale
simple, mais ne garantit pas la justesse d’une acquisition sagittale, coronale ou oblique
incomplètement décrite.

---

## 8. Décimation et profils de performances

### 8.1. Principe

La décimation ne supprime pas des coupes. Elle augmente le pas entre les pixels retenus sur
les deux axes de chaque image. Pour (S) coupes, (R) lignes, (C) colonnes et un pas
(p), le nombre exact de candidats est :

```text
N(p) = S × ceil(R / p) × ceil(C / p)
```

Ainsi, un pas 2 conserve environ un point sur quatre par coupe, un pas 3 environ un sur neuf
et un pas 5 environ un sur vingt-cinq.

### 8.2. Profils proposés

| Profil | Pas minimal | Plafond | Usage |
|---|---:|---:|---|
| Grossier | 2 | 4 000 000 | aperçu rapide et machines modestes |
| Moyen | 1 | 16 000 000 | compromis entre densité et mémoire |
| Maximum | 1 | aucun | un pixel DICOM par point |

Pour les deux premiers profils, le constructeur augmente le pas jusqu’à respecter le
plafond avant d’allouer les listes. Le profil Maximum désactive cette adaptation.

### 8.3. Coût indicatif

Un point anatomique final conserve trois coordonnées, une intensité, une valeur HU et un
indice de coupe, soit environ 24 octets de données flottantes côté processeur. Le GPU reçoit
principalement la position, la valeur HU et l’indice de coupe, soit environ 20 octets par
point, hors surcharge des pilotes et des objets OpenGL.

Ces valeurs sont des minima théoriques. Pendant la construction, les listes et leur
conversion en tableaux peuvent augmenter sensiblement le pic mémoire. Seize millions de
points représentent donc déjà plusieurs centaines de mégaoctets. Une série de 572 coupes de
512 × 512 pixels contient près de 150 millions de pixels : le mode Maximum peut alors
demander plusieurs gigaoctets et dépasser les capacités pratiques du poste.

### 8.4. Reconstruction lors du changement de profil

Le profil est un paramètre de construction, contrairement aux réglages de couleur. Lors de
sa modification :

1. la construction précédente est annulée ;
2. les mêmes DICOM et les mêmes masques sont réutilisés ;
3. une nouvelle tâche de travail est lancée ;
4. les boucles vérifient le jeton d’annulation à chaque coupe et à chaque ligne ;
5. un numéro de version empêche un ancien résultat de remplacer le plus récent ;
6. le statut affiche le profil, le nombre de points et le pas obtenu.

---

## 9. Rendu GPU et apparence sphérique

### 9.1. Vertex shader

Le vertex shader reçoit, pour chaque point :

- sa position 3D ;
- sa valeur HU ;
- son indice de coupe.

Il applique successivement les matrices de modèle, de vue et de projection. La taille
projetée dépend de la distance à la caméra et reste bornée entre 1 et 18 pixels :

```text
taille = clamp(taille_utilisateur / max(0,55 ; 0,45 × profondeur), 1 ; 18)
```

Le shader calcule également la visibilité selon la plage de coupes et le plan actif. Les
points exclus ne nécessitent donc aucune reconstruction du volume.

### 9.2. Fragment shader

OpenGL rasterise d’abord un carré pour chaque point. Les coordonnées locales
`gl_PointCoord` sont ramenées dans le domaine ([-1,1]^2). Les fragments dont la distance
au centre dépasse le rayon unité sont supprimés.

Une approximation sphérique est ensuite calculée :

```text
z_local = sqrt(max(0, 1 - x² - y²))
éclairage = 0,42 + 0,58 × z_local
```

Une fonction `smoothstep` atténue le contour. Le résultat est un disque aux bords doux,
plus lumineux au centre, donnant une impression de sphère sans maillage supplémentaire.

### 9.3. Transparence et profondeur

L’anatomie semi-transparente ne peut pas être traitée comme une surface opaque. Une première
correction fondée sur l’écriture de profondeur a montré qu’un voxel sombre et faiblement
opaque pouvait bloquer les os lumineux situés derrière lui, produisant une moitié noire.
Une seconde tentative de composition avant-vers-arrière fondée sur l’alpha de destination a
suraccumulé les couches d’un tampon qui n’était pas strictement monotone, donnant un volume
trop clair. Ces deux stratégies ont été abandonnées.

Le rendu final conserve la fusion qui produisait la tonalité correcte :

```text
source = GL_SRC_ALPHA
destination = GL_ONE_MINUS_SRC_ALPHA
```

L’écriture de profondeur reste désactivée pour l’anatomie. En revanche, le nuage exploite le
fait que ses points sont contigus par indice de coupe. Lors du chargement GPU, le contrôle
enregistre le début et le nombre de points de chaque coupe. Il calcule également la direction
spatiale allant de la première coupe à la dernière.

À chaque image, le produit scalaire entre cette direction et le vecteur caméra détermine le
parcours :

```text
direction_coupes · vecteur_caméra ≥ 0 : ordre croissant
direction_coupes · vecteur_caméra < 0 : ordre décroissant
```

Les coupes sont ainsi composées globalement arrière-vers-avant quand la caméra passe du haut
vers le bas. Aucun tableau de positions ni tampon GPU supplémentaire n’est nécessaire. Le
coût ajouté est limité à un appel `glDrawArrays` par coupe, soit quelques centaines
d’appels au lieu d’un tri de plusieurs dizaines de millions de points.

Cette méthode reste une approximation pour une vue parallèle au plan des coupes, car les
points internes à une même coupe ne sont pas triés. Elle cible directement l’inversion
haut/bas observée tout en conservant la luminosité historique du modèle.

Le curseur à 100 % nécessitait cependant une sémantique distincte. Dans le shader historique,
l’alpha valait encore (t × opacité × bord), où (t) dépend des HU. Même avec une opacité
globale égale à un, la majorité des points restait donc translucide et sensible au
changement d’ordre à l’horizon.

Au point terminal du curseur, le moteur active maintenant un chemin de surface opaque :

1. les fragments dont la rampe HU est inférieure à 0,01 sont écartés ;
2. les fragments restants reçoivent une opacité centrale égale à un, avec seulement un bord
   adouci ;
3. l’écriture dans le Z-buffer est activée ;
4. le nuage est dessiné en un seul appel, sans branche de tri croissant ou décroissant ;
5. le fragment le plus proche de la caméra détermine la surface visible ;
6. la profondeur est vidée avant les carotides et le plan pour préserver les surcouches.

Ce chemin supprime par construction toute discontinuité liée à la ligne d’horizon lorsque
l’utilisateur demande 100 % d’opacité. Entre 2 et 99 %, le rendu reste volontairement
volumique et utilise le tri global par coupes.

### 9.4. Tampons distincts

L’anatomie, la segmentation carotidienne et l’indicateur du plan utilisent des tampons
séparés. La couche carotidienne peut donc être masquée sans modifier l’anatomie. Elle est
dessinée en cyan clair, avec une taille légèrement supérieure et une opacité élevée.

La fonction `glBlendFunc`, non exposée directement par l’interface minimale d’Avalonia,
est obtenue à l’exécution par `GlInterface.GetProcAddress`. Cette interopérabilité nécessite
l’autorisation des blocs C# non sûrs dans le projet Desktop.

---

## 10. Navigation et interaction

La caméra est une caméra orbitale en perspective. Sa position est définie par un azimut, une
élévation, une distance et une cible.

- **Glisser gauche :** modification de l’azimut et de l’élévation ;
- **Maj + glisser gauche ou bouton central :** déplacement de la cible dans les axes droit
  et haut de la caméra ;
- **Molette :** variation de la distance, bornée entre 0,5 et 8 unités ;
- **Réinitialisation :** restauration de la cible, de la distance et des angles initiaux.

Le déplacement latéral, absent de la première version, permet de conserver une région
d’intérêt hors du centre géométrique du volume.

Les contrôles de réglage sont placés dans la barre latérale et non au-dessus du contrôle
OpenGL. Ils restent ainsi accessibles sans que la surface 3D intercepte leurs événements.

---

## 11. Segmentation carotidienne en trois dimensions

### 11.1. Origine des données

L’API retourne des masques binaires associés aux images effectivement analysées. Le
visualiseur décode ces masques et conserve l’indice de coupe source :

```text
indice_source = première_coupe + indice_du_masque × pas_API
```

Aucune modification du contrat distant n’a été introduite.

### 11.2. Mise en correspondance spatiale

La résolution du masque peut différer de celle de l’image DICOM. Le centre de chaque pixel
positif est projeté vers la ligne et la colonne correspondantes de la coupe source. La
fonction géométrique utilisée est ensuite la même que pour l’anatomie, de même que la
normalisation finale.

Cette réutilisation évite qu’un masque soit correctement superposé en 2D mais déplacé en 3D.

### 11.3. Choix de fidélité

Le système applique trois règles conservatrices :

- seuls les masques effectivement reçus sont représentés ;
- aucune interpolation n’est créée entre les coupes non analysées ;
- les carotides gauche et droite ne sont pas colorées séparément, car le contrat fournit un
  masque combiné.

L’option **Afficher la carotide** agit uniquement sur cette couche. Si l’anatomie 3D a été
construite avant la fin de l’analyse distante, la réception des masques déclenche une nouvelle
construction afin de compléter la couche carotidienne sans inventer les coupes absentes.

---

## 12. Découpe du volume

### 12.1. Plage locale de coupes

Chaque point transporte son indice de coupe. Le vertex shader conserve un point si :

```text
coupe_min ≤ indice_source ≤ coupe_max
```

Les limites sont inclusives. La plage est initialisée depuis la sélection de l’analyse, puis
devient indépendante. Sa modification ne renvoie aucune donnée à l’API et ne change pas les
résultats cliniques.

### 12.2. Plan paramétrique

Un plan est représenté par une normale unitaire (n) et un décalage (d) :

```text
n · P + d = 0
```

L’utilisateur manipule une représentation plus accessible : azimut, élévation, décalage en
millimètres et côté conservé. Le vertex shader évalue la distance signée et rejette un côté
du plan. La commande **Inverser** change le signe de la normale et du décalage.

Une grille cyan de 32 subdivisions visualise le plan actif. Elle est construite à partir de
deux axes orthogonaux appartenant au plan.

### 12.3. Plan défini depuis la vue 2D

L’outil **Définir un plan de coupe 3D** permet de dessiner une ligne sur la coupe courante.
La chaîne de calcul est la suivante :

1. activation immédiate du mode dessin ;
2. capture des événements par un calque Avalonia transparent ;
3. calcul du rectangle réellement occupé par l’image affichée avec
   `Stretch="Uniform"` ;
4. compensation des bandes de letterboxing ;
5. conversion des extrémités en coordonnées normalisées ;
6. projection de ces extrémités dans l’espace patient ;
7. calcul de la normale du plan ;
8. conversion du décalage normalisé en millimètres ;
9. activation du plan et ouverture de la vue 3D.

Soient (A) et (B) les extrémités patient de la ligne, et (N_s) la normale de la coupe.
Le plan recherché contient la ligne et la direction normale à la coupe. Sa normale vaut :

```text
n = normaliser((B - A) × Ns)
d = -n · A
```

Un tracé inférieur à cinq pixels écran est rejeté, tout comme une ligne dégénérée après
normalisation.

### 12.4. Gestion du calque transparent

Un contrôle Avalonia sans fond peut ne recevoir aucun événement avant d’avoir dessiné une
géométrie. `CutLineOverlayControl` implémente donc `ICustomHitTest` et déclare explicitement
toute sa surface interactive pendant le mode dessin. La construction potentiellement longue
du volume est reportée après la fin du tracé, ce qui rend l’activation du bouton immédiate.

---

## 13. Asynchronisme et robustesse

La construction du volume est exécutée par `Task.Run` afin de ne pas bloquer le thread de
l’interface. Un `CancellationTokenSource` lié à celui de l’appelant gère l’annulation.

Deux mécanismes sont complémentaires :

- **annulation coopérative :** le constructeur interrompt ses boucles dès qu’un nouveau
  profil ou un nouvel appel invalide le travail ;
- **version de construction :** même si une opération ancienne se termine tardivement, son
  résultat ne peut pas remplacer le nuage plus récent.

Les exceptions sont capturées et transformées en état lisible dans l’interface. Les tampons
OpenGL ne sont remplacés qu’après obtention d’un `VolumePointCloud` cohérent.

Les réglages appliqués comme uniformes — HU, palette, opacité, taille, plage et plan — sont
immédiats et ne relancent pas la construction. Le profil de performances constitue
l’exception, puisqu’il modifie le nombre de points.

---

## 14. Validation

### 14.1. Stratégie automatisée

Les tests sont répartis entre la bibliothèque DICOM headless et l’application Desktop.

| Domaine validé | Exemples |
|---|---|
| Décodage | valeurs 16 bits signées et non signées, extension de signe |
| Densité | pente, intercept et conservation des HU |
| Géométrie | axial, sagittal, coronal, oblique et latéralité |
| Budget | plafonds adaptatifs, pas effectif et mode Maximum |
| Annulation | interruption d’une construction demandée |
| Masques | redimensionnement, indices source, coupes absentes |
| Plan | lignes horizontales, verticales, diagonales, inversées et dégénérées |
| Plage | initialisation, bornage, indépendance et réinitialisation |
| View-model | résultat obsolète, reconstruction et valeurs par défaut |
| Régression | vue 2D, API, analyse et fenêtrage |

### 14.2. Résultats actuels

La vérification Release effectuée sur l’état décrit donne :

- `DeepBridge.Dicom.Tests` : 63 tests réussis ;
- `DeepBridge.Desktop.Tests` : 85 tests réussis ;
- total : **148 tests réussis** ;
- compilation Release : **zéro avertissement et zéro erreur**.

Les avertissements sont traités comme des erreurs dans la configuration Release.

### 14.3. Validation manuelle nécessaire

Les tests unitaires ne créent pas un contexte OpenGL représentatif de chaque poste. Les
points suivants nécessitent encore une vérification interactive sur les séries de référence :

- compilation et comportement des shaders selon le pilote ;
- fluidité des trois profils ;
- qualité visuelle des transparences ;
- cohérence du plan sur des acquisitions obliques ;
- visibilité de la segmentation réelle ;
- comportement avec la mise à l’échelle de l’écran ;
- consommation CPU, mémoire et GPU.

Aucun chiffre de fréquence d’images ou de temps de construction n’est actuellement présenté
comme résultat scientifique, faute de protocole de benchmark reproductible.

---

## 15. Limites actuelles

### 15.1. Limites du modèle de rendu

Le système ne réalise pas un rendu volumique par lancer de rayons. Il ne fournit donc ni
échantillonnage trilineaire dans une texture 3D, ni fonction de transfert volumique composée
le long de chaque rayon. Les points translucides ne sont pas triés ; une région dense peut
changer légèrement selon l’ordre de dessin ou l’angle de vue.

Les sprites ont une taille exprimée à l’écran. Ils ne représentent pas exactement les
dimensions physiques anisotropes d’un voxel DICOM. Augmenter leur taille remplit les espaces,
mais n’ajoute aucune information anatomique.

### 15.2. Limites de performances

Le mode Maximum n’a pas de plafond adaptatif. Sur une grande série, les listes de
construction, les tableaux finaux et les tampons GPU peuvent provoquer une forte pression
mémoire, un temps de transfert important ou un échec d’allocation.

Le système affiche un état textuel, mais pas encore une progression en pourcentage. Il ne
mesure pas automatiquement la mémoire vidéo disponible et ne choisit pas le profil selon les
capacités du GPU.

### 15.3. Limites DICOM

Seuls les buffers de pixels complets alloués sur 16 bits sont pris en charge par la
conversion actuelle. Les formats compressés doivent avoir été décodés en amont. Les séries
sans géométrie patient complète utilisent un empilement de secours qui n’est pas fiable pour
toutes les orientations.

### 15.4. Limites de la segmentation

Le masque retourné est combiné et ne permet pas une séparation fiable gauche/droite. Les
coupes omises par l’échantillonnage de l’API restent vides dans la couche 3D. Cette absence
est volontaire : interpoler aurait créé une information non fournie par le modèle.

### 15.5. Limites de la découpe

Un seul plan arbitraire est actif à la fois. La coupe élimine un demi-espace entier ; elle ne
constitue pas un outil de segmentation libre. Le retrait du support de tête dépend donc de
la possibilité de le séparer de l’anatomie par un plan sur la coupe choisie.

### 15.6. Limites cliniques

Le visualiseur est un outil de recherche et d’assistance visuelle. Il n’est ni certifié ni
validé comme dispositif médical. Les palettes, valeurs HU par défaut, orientations et
mesures de performance doivent être évaluées sur un ensemble représentatif de données et
par des utilisateurs compétents avant tout usage clinique.

---

## 16. Perspectives d’amélioration

Les évolutions suivantes sont recommandées, par ordre de portée technique croissante :

1. ajouter des mesures reproductibles du temps de construction, de la mémoire et des images
   par seconde ;
2. afficher une progression par coupe pendant la construction ;
3. estimer la mémoire avant d’autoriser le profil Maximum et avertir l’utilisateur ;
4. adapter automatiquement la taille des sprites au pas d’échantillonnage ;
5. améliorer le rendu haute densité par une transparence pondérée indépendante de l’ordre ;
6. trier ou regrouper les points selon la caméra lorsque le coût reste acceptable ;
7. proposer plusieurs plans ou une boîte de coupe ;
8. faire évoluer l’API vers des masques gauche et droit distincts ;
9. étudier une interpolation explicitement signalée pour la seule visualisation, sans la
   confondre avec une segmentation mesurée ;
10. comparer le point-cloud à un rendu volumique par texture 3D et lancer de rayons ;
11. étendre le décodage aux autres profondeurs et encodages DICOM ;
12. mettre en place un protocole de validation visuelle sur séries axiales et obliques.

---

## 17. Conclusion

L’amélioration du visualiseur 3D a transformé un nuage de points technique en un outil
d’exploration volumique cohérent avec la géométrie DICOM. La conservation des unités
Hounsfield, le calcul dans l’espace patient et l’exécution des fonctions de transfert sur le
GPU rendent les réglages immédiats et évitent de reconstruire le volume pour chaque
modification visuelle.

La représentation carotidienne, la plage locale, le plan paramétrique et le tracé 2D
répondent aux besoins fonctionnels principaux, notamment l’exclusion du support de tête.
Les profils Grossier, Moyen et Maximum rendent explicite le compromis entre fidélité et
ressources.

Le résultat reste volontairement un rendu par points. Cette approche a permis une
intégration progressive, testable et compatible avec l’architecture existante, mais elle ne
doit pas être confondue avec un moteur volumique diagnostique. La poursuite du projet devra
donc associer optimisation mesurée, validation sur données représentatives et étude d’une
composition volumique plus rigoureuse.

---

## 18. Glossaire

- **DICOM :** standard d’échange et de description des images médicales.
- **HU :** unité Hounsfield, densité radiologique remise à l’échelle.
- **LPS :** repère patient Left–Posterior–Superior.
- **Voxel :** échantillon volumique ; dans ce projet, un pixel de coupe positionné en 3D.
- **Point sprite :** primitive ponctuelle rasterisée comme un carré puis façonnée par shader.
- **Décimation :** réduction régulière du nombre de pixels transformés en points.
- **Vertex shader :** programme GPU exécuté pour chaque sommet ou point.
- **Fragment shader :** programme GPU calculant couleur et opacité des fragments.
- **Uniforme :** paramètre GPU commun aux points d’un appel de rendu.
- **Letterboxing :** bandes vides créées lorsque l’image conserve ses proportions.
- **Plan de coupe :** plan séparant l’espace en deux demi-espaces, dont un seul est conservé.
- **MVVM :** séparation entre modèle, état de présentation et vue.

---

## 19. Références internes au projet

- [Guide du visualiseur 3D](./3d%20viewer.md)
- [Historique des décisions](./HISTORY.md)
- [Construction du nuage de points](../desktop/src/DeepBridge.Dicom/src/Volume/VolumePointCloudBuilder.cs)
- [Structure des données de rendu](../desktop/src/DeepBridge.Dicom/src/Volume/VolumePointCloud.cs)
- [Construction des plans](../desktop/src/DeepBridge.Dicom/src/Volume/VolumePlaneFactory.cs)
- [Conversion HU](../desktop/src/DeepBridge.Dicom/src/Imaging/DicomWindowRenderer.cs)
- [View-model 3D](../desktop/src/DeepBridge.Desktop/src/Presentation/ViewModels/Volume3DViewModel.cs)
- [Contrôle de rendu OpenGL](../desktop/src/DeepBridge.Desktop/src/Infrastructure/Rendering/Volume3DControl.cs)
- [Calque de tracé 2D](../desktop/src/DeepBridge.Desktop/src/Infrastructure/Rendering/CutLineOverlayControl.cs)
- [Tests DICOM](../desktop/tests/DeepBridge.Dicom.Tests)
- [Tests Desktop](../desktop/tests/DeepBridge.Desktop.Tests)
