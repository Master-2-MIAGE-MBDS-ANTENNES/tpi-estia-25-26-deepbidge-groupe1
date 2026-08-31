# Visualiseur DICOM 3D de DeepBridge

## Objectif

Pour une présentation académique complète de la problématique, de l’architecture, des
méthodes et des limites, consulter le [rapport consacré au visualiseur 3D](./presentation_3d.md).

La vue 3D est un outil interactif de visualisation de la série DICOM chargée. Elle permet
d’explorer l’anatomie selon sa densité en unités Hounsfield, d’inspecter la segmentation
retournée par l’API d’analyse des sténoses et de retirer des structures gênantes grâce à
une plage de coupes et à un plan de coupe arbitraire.

Il ne s’agit pas d’un moteur de rendu volumique diagnostique par lancer de rayons. La
transparence repose sur une composition approximative de points et la géométrie
carotidienne affichée est limitée aux masques réellement retournés par le service.

## Commandes utilisateur

Les réglages 3D se trouvent dans la barre latérale gauche principale, hors de la surface
OpenGL. Le moteur de rendu ne peut donc pas intercepter leurs interactions à la souris ou
au toucher.

### Caméra

- Glisser avec le bouton gauche : tourner autour de la cible courante.
- Maj+glisser avec le bouton gauche, ou glisser avec le bouton central : déplacer le point
  de vue et sa cible.
- Molette : zoomer ou dézoomer.
- **Réinitialiser la caméra** : restaurer l’azimut, l’élévation, la distance et la cible
  d’origine.

### Affichage anatomique

- **Palette** : Os, Niveaux de gris, Angiographie ou Thermique.
- **Centre HU** et **Largeur HU** : définir la rampe qui transforme la densité en couleur
  et en opacité.
- **Opacité** : de 2 à 99 %, multiplier la transparence volumique fondée sur les HU ; à
  100 %, activer une véritable surface extérieure opaque avec Z-buffer.
- **Lissage / taille** : modifier le diamètre projeté des sprites.
- **Réinitialiser la 3D** : restaurer les valeurs d’affichage, la plage locale complète,
  l’affichage carotidien, l’absence de plan et la caméra initiale.

La palette 2D est indépendante : Niveaux de gris, Niveaux inverses ou Fer chaud. Le choix
d’une palette ne modifie jamais les images encodées et envoyées à l’API.

### Surbrillance carotidienne

**Afficher la carotide** commande la couche cyan du volume. La case n’est active que si le
volume courant contient des points issus de la segmentation.

L’API renvoie un masque binaire combiné par image traitée. Le visualiseur affiche donc une
seule couche carotidienne cyan. Il ne déduit pas arbitrairement les côtés gauche et droit
et n’interpole pas les coupes omises par l’échantillonnage de la requête.

### Plage de coupes

Les deux valeurs indexées à partir de 1 sous **PLAGE D’AFFICHAGE** limitent l’anatomie et la
couche carotidienne à une plage de coupes inclusive. La découpe est appliquée dans le
vertex shader et son effet est immédiat.

La plage est initialisée depuis celle de l’analyse clinique. Elle devient ensuite propre à
la vue 3D. La modifier ne change pas les entrées NASCET/ECST et ne déclenche aucune requête
API. **Reprendre la plage d’analyse** recopie la dernière plage d’analyse dans la plage
locale.

### Plan de coupe arbitraire

Un plan est défini par :

- son état actif ou inactif ;
- son azimut en degrés ;
- son élévation en degrés ;
- son décalage signé par rapport au centre du volume, affiché en millimètres ;
- le côté conservé.

Le shader écarte les points du côté supprimé. **Inverser** change le côté conservé et
**Effacer** désactive puis remet le plan à zéro. Une grille cyan matérialise le plan actif
dans la vue 3D.

Pour définir le plan depuis une image :

1. Revenir à la vue 2D et sélectionner la coupe pertinente.
2. Choisir **Définir un plan de coupe 3D** : le mode tracé et le curseur en croix
   s’activent immédiatement, sans attendre la construction du volume.
3. Tracer une ligne sur l’image DICOM affichée.
4. Le visualiseur convertit cette ligne en plan dans l’espace patient puis ouvre l’aperçu
   3D.
5. Utiliser **Inverser** si le mauvais côté est conservé, puis ajuster l’angle ou le
   décalage si nécessaire.

Le calque transparent implémente `ICustomHitTest` afin de recevoir les événements avant
qu’une première ligne existe. Il calcule le rectangle réellement occupé par l’image avec
`Stretch="Uniform"`. Les bandes latérales ou verticales ne décalent donc pas les
extrémités. Un tracé inférieur à cinq pixels écran est rejeté. Si le volume n’existe pas
encore, il est construit après le tracé, juste avant la conversion et l’activation du plan.

## Architecture du rendu

### Construction du volume

`VolumePointCloudBuilder` effectue un passage en arrière-plan sur la série :

1. Décoder les pixels stockés sur 16 bits, y compris l’extension de signe définie par
   `BitsStored`.
2. Appliquer `RescaleSlope` et `RescaleIntercept` afin de conserver les valeurs HU
   physiques.
3. Fenêtrer le tableau HU déjà décodé uniquement pour maintenir les données d’intensité
   historiques.
4. Placer les pixels échantillonnés dans l’espace patient à partir de
   `ImageOrientationPatient`, `ImagePositionPatient` et `PixelSpacing`.
5. N’utiliser l’empilement par indice qu’en l’absence de la géométrie DICOM nécessaire.
6. Inscrire les limites de l’espace patient dans un cube de rendu sans déformer les
   proportions.
7. Mapper les pixels des masques retournés avec la même géométrie de coupe et la même
   transformation de normalisation.

Le panneau 3D expose trois profils de densité :

- **Grossier — rapide** : pas minimal de 2 et plafond de 4 millions de points, comme
  l’aperçu initial ;
- **Moyen — 16 M maximum** : pas minimal de 1 et plafond adaptatif de 16 millions ;
- **Maximum — un pixel par sphère** : pas de 1 sans plafond de décimation ; chaque pixel
  DICOM devient un point.

Le constructeur augmente le pas avant l’allocation lorsqu’un profil possède un plafond. Le
mode Maximum conserve le pas 1 et peut consommer plusieurs gigaoctets sur une grande série.
Un changement de profil annule toute construction en cours, relance le volume avec les mêmes
DICOM et masques, puis rejette tout résultat devenu obsolète. Le statut indique le profil et
le pas réellement appliqué.

`VolumePointCloud` contient :

- les positions XYZ normalisées de l’anatomie ;
- une valeur HU physique par point anatomique ;
- un indice de coupe source par point anatomique ;
- les positions XYZ normalisées des carotides ;
- un indice de coupe source par point carotidien ;
- la transformation espace patient → espace de rendu `VolumeTransform`.

### Rendu GPU

`Volume3DControl` envoie l’anatomie et les carotides dans des tampons distincts. Les
modifications de HU, palette, opacité, taille, plage, plan ou caméra sont des uniformes et
ne reconstruisent jamais la géométrie côté processeur.

Chaque voxel est un point OpenGL toujours orienté vers la caméra. Le fragment shader :

- supprime les fragments situés hors du disque ;
- applique une transition douce sur les bords ;
- approxime une normale sphérique pour donner du relief ;
- transforme les HU avec la palette et la rampe d’opacité choisies ;
- utilise `glBlendFunc(GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA)`.

L’anatomie translucide conserve la fusion visuelle classique
`GL_SRC_ALPHA, GL_ONE_MINUS_SRC_ALPHA` et n’écrit pas une profondeur opaque. Pour éviter
qu’un changement haut/bas inverse la face et l’arrière-plan, les points sont regroupés en
plages contiguës par coupe source lors de leur envoi au GPU. Le vecteur entre la première et
la dernière coupe est comparé à la caméra à chaque image. Les coupes sont alors dessinées
dans le sens croissant ou décroissant afin de rester globalement arrière-vers-avant.

Cette méthode ne duplique pas les positions et ne trie pas individuellement plusieurs
millions de points. Elle ajoute au plus un appel de dessin par coupe.

À **100 % d’opacité**, un chemin distinct désactive ce tri translucide. Tout point dont la
rampe HU est pratiquement nulle est écarté ; les autres deviennent opaques au centre de leur
sprite et écrivent dans le Z-buffer. Le fragment le plus proche gagne alors indépendamment
de l’ordre DICOM et du franchissement de la ligne d’horizon. La profondeur est effacée avant
les carotides et l’indicateur du plan afin qu’ils restent visibles comme des surcouches.

Avalonia n’expose directement que les appels OpenGL essentiels. `glBlendFunc` est donc
résolu depuis le contexte actif avec `GlInterface.GetProcAddress`, sans ajouter de
dépendance au projet.

### Cycle de construction

`Volume3DViewModel.BuildAsync` :

- exécute la construction sur un thread de travail ;
- lie son annulation à celle de l’appelant ;
- annule la construction précédente ;
- affecte un numéro croissant à chaque construction ;
- ignore le résultat d’une construction plus ancienne ;
- publie l’état et le nombre de points anatomiques et carotidiens.

La série complète est construite une seule fois afin qu’un élargissement de la plage locale
reste instantané. Basculer entre les vues réutilise le volume existant. Si l’analyse se
termine après la première construction, le volume est reconstruit pour intégrer les masques
retournés.

## Règles géométriques

Les coordonnées de rendu respectent la gauche et la droite du patient :

- X du rendu : gauche du patient ;
- Y du rendu : direction supérieure, vers la tête ;
- Z du rendu : vers l’observateur, soit l’opposé de la direction postérieure du patient.

Pour un plan défini par une ligne, les deux extrémités normalisées sont projetées sur la
coupe DICOM courante. Le plan contient la ligne tracée et la normale de la coupe. Sa normale
est le produit vectoriel de la direction de la ligne par la normale de la coupe. Le
décalage normalisé est converti en millimètres avec l’échelle du plus grand côté enregistrée
dans la transformation du volume.

Inverser la direction de la ligne inverse le côté initialement conservé. La commande
explicite **Inverser** reste le moyen de correction de référence.

## Tests et vérification

La couverture automatisée comprend :

- la conversion HU des pixels stockés signés et non signés ;
- l’application de la pente et de l’ordonnée à l’origine de remise à l’échelle ;
- la conservation de l’air et des valeurs HU physiques ;
- les plafonds Grossier/Moyen et le pixel intégral du profil Maximum ;
- les orientations patient axiale, sagittale, coronale et oblique ;
- l’absence d’inversion gauche/droite ;
- le redimensionnement des masques dans l’espace DICOM puis dans celui du volume ;
- les indices de coupe des points carotidiens ;
- les lignes horizontales, verticales, diagonales, inversées et dégénérées ;
- l’initialisation, le bornage, l’indépendance et la remise à zéro de la plage locale ;
- les valeurs 3D par défaut et la restauration de la visibilité carotidienne ;
- l’annulation et le rejet des résultats obsolètes par les modèles de présentation ;
- les tests de non-régression existants du rendu 2D, de l’analyse, de l’API et du
  fenêtrage.

Résultat de vérification actuel :

- `DeepBridge.Dicom.Tests` : 63 réussis ;
- `DeepBridge.Desktop.Tests` : 85 réussis ;
- total : 148 réussis ;
- compilation Release : zéro avertissement et zéro erreur.

## Limites connues

- Le profil Maximum ne possède pas de plafond adaptatif : sur une série complète de centaines
  de coupes, son coût mémoire peut atteindre plusieurs gigaoctets.
- La transparence des points n’est pas un lancer de rayons volumique indépendant de l’ordre.
  Les régions très denses peuvent encore dépendre de l’échantillonnage et de l’ordre de
  dessin.
- Le masque carotidien est combiné. Une coloration gauche/droite fiable nécessiterait une
  évolution future du contrat API.
- L’échantillonnage de l’API crée volontairement des espaces dans la couche carotidienne 3D.
  Le visualiseur n’invente pas les segmentations manquantes.
- Les séries dépourvues de balises d’orientation ou de position utilisent l’empilement axial
  de secours documenté.
- Le comportement des pilotes graphiques et les valeurs HU par défaut doivent encore être
  vérifiés interactivement sur des postes cliniques et des séries représentatives.
