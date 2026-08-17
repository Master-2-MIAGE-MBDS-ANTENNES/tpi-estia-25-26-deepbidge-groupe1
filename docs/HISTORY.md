# DeepBridge — Journal des décisions

Ce fichier garde la trace des **décisions techniques** : pourquoi on a changé quelque chose,
ce qu'on a écarté, et comment on l'a vérifié. Il sert de base au rapport de projet.

État actuel du dépôt et démarrage : `README.md`. Ruptures du contrat HTTP :
`contracts/CHANGELOG.md`. Travail clinique restant (O1/O2/O3) : issues GitHub.

L'état d'origine du dépôt, avant la refonte, reste accessible via le tag Git
`legacy-pre-refactor`.

---

## 2026-08-17 — Vingt réglages balayés : ce n'est pas une question de réglage

Le garde-fou rendu unidirectionnel levait un plafond démontré, mais **ne changeait rien en
pratique** : rejoué sur les trois premières études avec les amorces d'origine, exactement les
mêmes coupes, au masque près. Il fallait donc chercher ailleurs, et le chercher par la mesure.

Quatre axes ont été balayés sur 14 études, en rejouant **les amorces de la campagne**, de
sorte que seuls les garde-fous varient. Le témoin de dérive est la densité traversée : une
piste qui quitte l'artère opacifiée le montre en HU.

| Axe balayé | Meilleur NASCET médian | ≥ 50 % | Ce que ça coûte |
|---|---|---|---|
| Plancher d'aire, forme (2,0 → 0,5 mm² ; remplissage 0,40 → 0,30) | 21,8 % | 0 / 11 | une étude perdue, densité stable |
| Croissance depuis l'amorce (x4 → x15), pas, centroïde | 19,2 % | 0 / 12 | **strictement plat**, centroïde relâché dégrade |
| Bande HU du lumen (600 → 350) | 19,7 % | 0 / 11 | sous 400, la couverture s'effondre (218 → 34 coupes) |
| Étage d'amorçage (⅓, ½, 60 %, ⅔) | 22,7 % | 0 / 8 | l'amorçage automatique ne réussit que sur 8 études /14 |

**Aucune configuration n'atteint 50 %, et le seuil chirurgical est à 70 %.** Le départ était
16,4 % ; le mieux obtenu est 22,7 %. Ce n'est pas un réglage mal choisi, c'est un plafond de
méthode.

### Deux hypothèses séduisantes, mesurées et abandonnées

**La plaque comptée comme lumière.** `annotate.py` accepte 150-600 HU alors que
`screen_annotations.py`, écrit plus tard, borne les artères à 460 en notant que la plaque
calcifiée dépasse 500. À une sténose, la plaque *est* ce qui bouche : l'inclure devait effacer
la lésion. Resserrer la bande n'a rien révélé et a détruit la couverture.

**L'arrêt à la bifurcation.** Les arrêts vers le haut se groupent à **52 % de la plage
cervicale**, et les motifs y ressemblent (centroïde qui saute, aire qui s'effondre). Mais
« 52 % = bifurcation » restait une lecture de manuel : le pic d'aire mesuré sur les
annotations tombe à **10 %** de la plage, pas à 52. Une étude rendue autour de son arrêt
montre non pas une bifurcation mais des **artefacts métalliques dentaires**. Quantifié sur les
14 études, ce lien est faible : 8/14 coupes d'arrêt plus sales que l'amorce, à peine mieux que
le hasard. **Ce qu'il y a à cet étage reste non établi**, et c'est la question ouverte.

### Ce qui est retenu : rien

Aucun réglage n'est modifié, et c'est le résultat. Le plancher d'aire a d'abord été descendu
de 2,0 à 1,0 mm² avant d'être remis : le balayage montre que les degrés ne bougent pas d'un
dixième (19,2 % dans les deux cas), et le self-check a montré que ce plancher **porte** —
la fenêtre de recherche ne faisant que 10 px de rayon, un fragment de paroi pharyngée y est
assez compact pour passer le garde-fou de forme, et c'est l'aire qui le rejette. Le témoin de
densité du balayage ne pouvait pas le voir : une paroi a la densité qu'il faut.

Le reste est laissé en place pour des raisons mesurées : la forme relâchée perd une étude, le
centroïde relâché divise la couverture par deux, et changer l'étage d'amorçage réduit de
moitié les études amorçables.

### Ce que ça dit du v4

Le segment que la campagne annote est la **carotide commune**, et chez ces patients elle est
saine : une variation de 17 % y est le résultat attendu, pas une anomalie. L'endartériectomie
porte sur la bifurcation et l'origine de l'interne, que le traqueur n'atteint pas.

**Un v4 entraîné sous n'importe lequel de ces réglages apprendrait la même chose que v3.**
Le verrou est la méthode d'annotation, pas ses paramètres — suivi d'une composante connexe
coupe à coupe depuis une amorce unique. En sortir demande soit une annotation manuelle des
coupes lésionnelles sur un sous-ensemble, soit une propagation d'une autre nature. Les deux
sont des décisions de projet, pas des correctifs.

---

## 2026-08-17 — La campagne ne pouvait pas annoter une sténose opérable

### Le chiffre qui ferme le débat

Le pipeline sous-estimait la sévérité, et trois causes étaient en lice : la bande analysée
qui monte dans le crâne, la qualité des contours sur les coupes serrées, la recherche de la
lésion sur le minimum d'une série. **Aucune des trois.**

Le NASCET a été recalculé sur la **vérité terrain** — les masques annotés à la main, modèle
hors circuit. Sur 44 études relues : **médiane 17,1 %, et 0/44 au seuil chirurgical.** Pire
que v3. Puis, carotide par carotide :

| Sur 67 carotides annotées | |
|---|---|
| NASCET maximum observé | **49,0 %** |
| carotides au-delà de 50 % | **0** |
| plafond prédit par `MAX_AREA_RATIO_TO_SEED = 4.0` | **50 %** |

La donnée bute exactement sur la constante. Un quart de l'aire, c'est la moitié du diamètre,
c'est NASCET 50 %.

### Le mécanisme

`annotate.py` propage la lumière depuis une amorce et s'arrête si l'aire s'écarte trop de
celle-ci — **dans les deux sens**. Or grossir loin de l'amorce est une fuite dans les tissus,
tandis que **rétrécir est la lésion elle-même**. Le traqueur s'arrêtait donc net sur chaque
sténose opérable, et les raisons d'arrêt le disaient déjà sans qu'on les lise : sur 188
arrêts, 118 « aucune lumière plausible » et 29 sur effondrement de l'aire (x0,1 à x0,3).

Le module avait pourtant identifié le risque un cran plus bas — `LUMEN_AREA_MM2` porte
« the floor is low on purpose: a severely stenosed lumen is small, and that is precisely what
the product measures ». Le plancher **relatif** défaisait le plancher **absolu**.

La chaîne complète : les annotations excluent les lésions → v3 apprend une carotide saine →
le NASCET est calculé sur des segments sains → 17 %. **Aucun réentraînement sur ces
annotations ne peut y changer quoi que ce soit**, et c'est la vraie réponse à « faut-il un
v4 ». Le garde-fou est désormais unidirectionnel.

### Ce qui plafonne encore, et qu'il faut mesurer avant de toucher

Le plancher absolu de 2,0 mm² impose à son tour un plafond, selon le calibre de l'amorce :

| amorce | plafond NASCET |
|---|---|
| 5 mm | 68 % |
| 6 mm | 73 % |
| 7 mm | 77 % |

C'est au ras du seuil chirurgical. Descendre `LUMEN_AREA_MM2[0]` vers 1,0 mm² le repousserait
vers 80 %, au prix d'un bruit accru. **Non fait** : changer deux seuils calibrés d'un coup
sans campagne pour les départager serait deviner, et c'est précisément ce qui a produit le
bug d'origine.

### Ce que ça coûte

Le correctif ne vaut que si **la campagne est relancée** : les annotations existantes
s'arrêtent toujours là où elles se sont arrêtées. Elles restent valides pour ce qu'elles
couvrent — un v4 n'a d'intérêt qu'après ré-annotation, pas avant.

---

## 2026-08-17 — Ce que le calcul refuse de mesurer

Constat en usage : sur certaines coupes les contours tombent sur la base du crâne ou sur un
vaisseau qui n'est pas la carotide. Audit d'une étude, bande de 221 coupes : diamètre médian
des contours retenus **8,4 mm** — une carotide interne fait 4 à 7 — **43 %** hors de
[3, 9] mm, et des pics à **13,2 mm**. Les dernières coupes de la bande sont au niveau des
sinus et du rocher, où plus aucune carotide cervicale n'existe.

**Les masquer à l'affichage aurait été la pire réponse.** Ces contours ne sont pas seulement
dessinés : leur aire alimente le NASCET, et la lésion est la **plus petite lumière mesurable
de la série**. Une tache parasite n'importe où dans les 221 coupes devient donc le degré
affiché. Cacher le contour aurait laissé le mauvais chiffre à l'écran, sans plus rien pour le
contester. Les deux règles ajoutées écartent donc le contour **avant la mesure** : le dessin
et le chiffre tombent ensemble.

| Règle | Ce qu'elle écarte | Ce qu'elle ne peut pas casser |
|---|---|---|
| Diamètre ≤ 14 mm | jugulaire, trachée, muscle | le **bulbe** (10-12 mm), référence de l'ECST |
| Lumière corroborée par une coupe voisine | tache isolée, sans continuité | une lésion courte : les valeurs sont **écartées, jamais lissées** |

Les deux bornes absentes comptent autant que celles qui sont là. **Pas de plancher de
diamètre** : une sténose serrée *est* une petite lumière, à 70 % de NASCET sur une distale de
6 mm elle fait 1,8 mm — un plancher effacerait les lésions opérables. **Pas de lissage** du
profil : une médiane glissante ramènerait la lumière sténosée vers ses voisines saines.

### Ce que la mesure a montré, y compris sur nos propres fixtures

Confronté au registre opératoire (7 études, tous ces patients ont été opérés), à règles
retirées puis remises : **les deux côtés mesurables passent de 42,9 % à 57,1 %**, et les
degrés produits ne bougent pas (NASCET max médian 45,7 %). Écarter un faux contour rend donc
des côtés mesurables au lieu d'en perdre.

Au passage, la borne haute a révélé que **cinq tests décrivaient des lumières de 15 à 30 mm**.
Personne ne l'avait vu faute de borne : les fixtures donnaient un champ de 40 cm là où le
client envoie un cadrage cervical. Corrigé, sans toucher aux rapports que ces tests vérifient.

### Le plancher de bruit effaçait les sténoses serrées

**Aucune des 7 études n'atteignait 70 % de NASCET, alors que toutes ont été opérées.** La
cause n'était ni le modèle ni les règles ci-dessus : c'était `MIN_LUMEN_AREA_PX2`, le plancher
de bruit, **compté en pixels**.

Un plancher en px² ne veut rien dire de constant. 2×2 px valent 0,49 mm² sur le cadrage
cervical que le client envoie, mais **9,7 mm² — une lumière de 3,5 mm** — dès qu'une coupe
entière est ramenée sur la même grille de 256. Or une lésion à 70 % de NASCET sur une distale
de 6 mm mesure **1,8 mm**. Le plancher supprimait donc exactement les lésions cherchées, et
d'autant plus qu'elles étaient serrées.

Passé en **mm²** (`MIN_LUMEN_AREA_MM2 = 0.5`, soit 0,8 mm de diamètre), il garde son intention
d'origine à l'échelle de production et cesse de dépendre de la grille. Contre le registre
opératoire : **les études atteignant le seuil chirurgical passent de 0/7 à 2/7.**

### Une piste séduisante, mesurée puis abandonnée

Le coupable désigné était le **diamètre du disque équivalent** : une sténose est un croissant
excentré, dont l'aire flatte la lumière résiduelle. Le remplacer par le **diamètre luminal
minimal** (transformée de distance, plus grand disque inscrit) semblait évident — le
`ponytail:` du module le proposait déjà comme voie de sortie.

Mesuré sur les mêmes coupes, à plancher neutralisé : médiane 48,9 % contre 46,2 %, et **1/7
études au seuil chirurgical contre 2/7**. Aucun gain, et une perte sur ce qui compte. La
raison est mécanique : NASCET est un **rapport**, et le disque inscrit rétrécit les calibres
de référence autant que la lésion. Le `ponytail:` a été corrigé pour dire que la piste est
fermée, sinon quelqu'un la rouvrira.

### La limite qui reste

**2/7 seulement**, là où les 7 patients ont été opérés. Le pipeline sous-estime encore la
sévérité. Ce n'est plus le plancher, ce n'est pas la métrique de diamètre — reste la bande
analysée, la qualité des contours sur les coupes serrées, et le fait que la lésion soit
cherchée sur le minimum d'une série entière. Prochain sujet, avec 7 études pour tout intervalle
de confiance.

La bande analysée reste le second : elle monte jusqu'au crâne parce que `MarginSlices = 60`
s'applique **symétriquement**, alors que sa justification documentée (ne pas rogner la
bifurcation) ne concerne qu'un bord. La rendre asymétrique demande de savoir de quel côté est
la tête — `DicomViewerViewModel` le sait (`_indexIncreasesTowardHead`), `SelectNeckRange` non.
Le correctif passe donc par la couche qui connaît l'orientation, pas par l'heuristique
calibrée. Non fait : ce composant est calibré sur 66 séries et se mesure avant de se changer.

---

## 2026-08-17 — Cliquer un dossier récent fermait l'application

Le raccourci « dossiers récents » plantait à tous les coups, et la trace désignait Avalonia
alors que la faute était à nous. `RememberRootFolder` remonte le dossier ouvert en tête de
liste par `Remove` puis `Insert` — légitime depuis le sélecteur de fichiers ou au démarrage.
Mais appelé depuis `SelectionChanged`, il modifie l'`ItemsSource` de la ListBox **pendant la
mise à jour de sélection de cette même ListBox**, ce qu'Avalonia interdit.

L'ouverture avait donc été **postée** sur le dispatcher plutôt qu'appelée, pour que la
sélection se termine avant que la liste se réordonne.

**Ce correctif n'a pas survécu, et c'est tant mieux.** Le passage des vues en MVVM (#55) a
remplacé la `ListBox` par un `ItemsControl` dont chaque ligne est un bouton lié à une
commande. Un `ItemsControl` n'a pas de modèle de sélection : la mise à jour pendant laquelle
la collection était mutée n'existe plus, et le contournement avec elle. La correction retenue
à la fusion est celle de #55.

Ce qui reste à en tirer : le défaut n'était pas dans le ViewModel — `RememberRootFolder` est
correct depuis ses trois points d'entrée — mais dans le fait de le déclencher depuis un
événement de sélection. Une liste d'actions se lie à des commandes, pas à une sélection.
Aucun test ne couvrait ce chemin, et aucun ne le couvre : la suite desktop s'arrête au
ViewModel, et monter un harnais Avalonia headless coûterait plus que ce qu'il protège.

---

## 2026-08-17 — v3 remplace v2, chiffres à l'appui

### Le modèle hérité n'était pas médiocre, il était faux

#11 demandait un Dice et ne pouvait pas le calculer : aucune vérité terrain n'existait. La
campagne d'annotation en a produit une, et la première mesure de v2 sur des coupes annotées
donne **Dice 0,027**. Ce n'est pas un modèle imparfait, c'est un modèle qui ne segmente pas
les carotides. Les figures affichées jusqu'ici en dérivaient toutes.

`compare_models.py` mesure les deux modèles sur les mêmes coupes, jamais vues à
l'entraînement. Sur le jeu de test — 7 patients, 984 coupes :

| | v2 | v3 |
|---|---|---|
| Dice | 0,027 | **0,741** |
| IoU | 0,017 | **0,664** |
| lumières manquées | 512 / 984 | **29 / 984** |

Passé dans le pipeline de production (`evaluate_model.py`, preset angio-carotides), le gain
se retrouve là où il compte — le côté sur lequel le NASCET est calculé :

| | v2 | v3 |
|---|---|---|
| deux contours bilatéraux | 25,0 % | **70,7 %** |
| deux contours du même côté — **NASCET faux** | 37,1 % | **17,1 %** |
| diamètre équivalent plausible | 41,7 % | **71,9 %** |

Les deux dernières lignes tiennent autant à la sélection des contours qu'au modèle : voir la
section suivante, qui ramène le même côté à 4,3 % et les bilatérales à 80,7 %.

**v3 devient le modèle par défaut.** Le fichier v2 reste au dépôt : il documente d'où l'on
part, et il n'y a pas de raison de détruire le témoin.

### La paire retenue vient des deux côtés, plus des deux plus grosses taches

Un modèle correct rendait encore 17,1 % de coupes avec les deux contours du même côté du
patient. La cause n'était pas le modèle : `select_carotid_contours` gardait **les deux plus
grosses taches du masque**. Or une carotide et la jugulaire qui la flanque sont toutes deux
plus grosses que la carotide d'en face — le vaisseau opposé était donc écarté alors qu'il
était bien segmenté, et son côté ressortait « non mesurable ».

Sélection passée à **la plus grosse tache de chaque côté de la ligne médiane, au plus une
par côté**. Deux règles s'ajoutent explicitement :

- **rien n'est inventé** pour un côté sans tache : il reste absent, et le domaine le déclare
  non mesurable. Fabriquer une mesure serait pire que ne pas en rendre.
- **aucun rapport de taille** entre les deux : une sténose serrée est précisément le cas où
  une lumière est plusieurs fois plus petite que l'autre. Un filtre de symétrie aurait écarté
  les lésions cherchées. Le plancher de bruit reste celui du domaine (`MIN_LUMEN_AREA_PX2`).

Sur les mêmes études, preset angio-carotides : contours du même côté **17,1 % → 4,3 %**,
paires bilatérales **70,7 % → 80,7 %**.

Le résidu de 4,3 % n'est pas le même défaut : ce sont des paires dont un contour tombe à
moins de 10 px de la médiane. La ligne médiane est prise au **centre de l'image**, pas au
centre du patient ; un patient décentré la fait mentir. C'est la limite suivante.

### L'époque se choisit sur le Dice, pas sur la perte

L'entraînement sélectionnait l'époque au `val_loss`. Sur une classe qui occupe **0,105 % des
pixels** — une lumière pour 947 pixels — avec une perte pondérée 70×, les deux quantités ne
vont pas dans le même sens : à l'époque 2 le Dice de validation doublait (0,25 → 0,52)
pendant que la perte montait (0,032 → 0,046). `restore_best_weights` aurait donc restitué les
poids de la **pire** époque. Sélection passée sur `val_dice_coefficient`, et un
`ModelCheckpoint` écrit la meilleure époque au fil de l'eau : une nuit de CPU est trop longue
pour être suspendue à la survie du processus. Arrêt effectif à l'époque 38 sur 40, meilleure
époque **30** (`val_dice` 0,765).

### La pondération de la perte n'était pas le problème

`class_weight = 70` était soupçonné de provoquer la sur-segmentation. Mesure faite,
l'équilibrage exact vaudrait ~946 : 70 en représente **7 %**, la pondération penche encore
largement du côté de la précision. Rien à corriger là.

### Le seuil de décision reste à 0,5

Balayé **sur la validation seule** — l'ajuster sur le test transformerait la dernière mesure
honnête en mesure flatteuse. La courbe est plate : Dice 0,774 à 0,50 contre 0,791 à 0,95, et
le test suit (0,714 → 0,741). Ces 0,027 se paient 13 lumières manquées de plus. Vérification
faite, ce ne sont pas les lumières serrées qui tombent — l'aire médiane des manquées (96 px)
dépasse celle des lumières annotées (69 px) — donc le NASCET n'est pas biaisé par le choix.
Un gain plat qui coûte des détections ne justifie pas de changer la configuration du service.

### Vérifié

- Jeu constitué par patient et non par étude : **48 patients distincts pour 50 études**, deux
  paires détectées et regroupées avant découpe.
- 47 études relues et approuvées sur 78 filtrées ; 33 études d'entraînement, 7 de validation,
  7 de test, aucun patient à cheval.
- Jeu contrôlé avant d'engager la nuit de calcul : x dans [0,1], y dans {0,1}, fraction de
  lumière 0,137 / 0,147 / 0,112 % — cohérente d'une partition à l'autre — et un montage visuel
  confirmant que masques et images se correspondent.

### Les limites, à dire telles quelles dans le rapport

- **4,3 % des coupes ne présentent toujours pas une paire franche**, faute d'une ligne
  médiane tirée du patient plutôt que du centre de l'image.
- `evaluate_model.py` échantillonne tout le dataset, dont des études vues à l'entraînement :
  ses pourcentages structurels sont optimistes. Seuls les Dice/IoU du tableau de test portent
  sur des patients jamais vus.
- 7 patients de test, c'est peu : l'intervalle de confiance sur 0,741 est large.

---

## 2026-08-16 — La campagne d'annotation, débloquée par l'étage d'amorçage

### Ce qui bloquait n'était pas l'anatomie

#51 concluait que 2 études sur 5 ne pouvaient pas être annotées, faute de pouvoir désigner
les carotides avec certitude. La cause était ailleurs : `annotate.py` amorçait au **tiers
supérieur** de la plage cervicale — la base du crâne, où carotide interne, branches externes
et vertébrales se serrent les unes contre les autres.

Au **tiers inférieur**, on est sur la carotide commune, sous la bifurcation, flanquée d'une
jugulaire que la phase artérielle laisse à ~170 HU contre ~300 HU. `study006`, déclarée
inannotable, s'amorce alors sans hésitation : 281 coupes. **Défaut changé.**

### Désigner par la symétrie, pas par le calibre

La première règle automatique — « la plus grosse lumière de chaque côté » — désignait une
calcification médiane à 445 HU. Ce qu'aucune autre structure du cou n'imite, c'est **la
paire** : deux lumières de même calibre, même densité, même hauteur, en miroir autour de la
ligne médiane. Sur 150 études : **108 amorçables, dont 74 sans réserve.**

### Le filtre de qualité, construit par échecs successifs

`screen_annotations.py` mesure avant de faire regarder. Chaque critère existe parce qu'un cas
concret est passé au travers du précédent :

| Critère | Ce qu'il attrape |
|---|---|
| Calibre ≥ 10 mm² | propagation sur une structure trop petite pour être une carotide |
| Ratio gauche/droite ≤ 2,5 | un côté sur la carotide, l'autre à côté |
| Écart à la médiane ≥ 35 px | propagation glissée sur une artère vertébrale |
| Densité ≥ 230 HU, p25 ≥ 220 | structure non opacifiée à côté du vaisseau |
| ≥ 30 coupes bilatérales | études trop maigres pour valoir leur risque |
| Voisin ≤ +80 HU | masque sur la jugulaire, l'artère étant le lobe d'à côté |

Le dernier critère est celui qui sert directement l'objectif « uniquement les carotides » :
une jugulaire assez opacifiée passe le seuil de densité pour elle-même, mais pas la
comparaison avec l'artère voisine. Sa borne haute compte autant que le seuil : cherchée
jusqu'à 600 HU, elle prenait les **plaques calcifiées** pour des artères et condamnait deux
études saines ; ramenée à 460 HU — la densité qu'un lumen opacifié ne dépasse pas — elle ne
retient que de vrais vaisseaux.

**Ce que ça change au protocole, et qu'il faut dire :** `review.py` demandait un humain sur
chaque masque. À cette échelle ce n'est pas tenable, et l'œil est peu fiable en planche de
contact — **deux études jugées inutilisables à l'écran ont été innocentées par la mesure**
(calibre 21 mm² / 353 HU pour l'une, 304 HU pour l'autre). La relecture visuelle sert
désormais à trancher ce que les mesures ne tranchent pas, à un zoom qui le permet.

Encore fallait-il que le zoom montre quelque chose : les planches étaient recadrées sur le
centre de l'**image**, si bien qu'un patient décentré voyait ses carotides coupées au bord
du champ de 90 mm. Recadrées sur le centroïde des masques, elles ont rendu visible en une
planche ce que le critère du voisin venait de signaler.

### Le découpage n'était pas étanche

`dataset.py` répartissait **par étude**, alors que le jeu compte 147 patients pour 149 études.
Les deux études d'un même patient pouvaient tomber de part et d'autre et flatter le Dice —
exactement ce que la docstring du module prétendait interdire. Regroupement **par `PatientID`**.

---

## 2026-08-16 — « Gauche » désignait la carotide droite du patient

### Le problème

`select_carotid_contours` rendait les deux contours retenus par abscisse croissante, et l'API
nommait le premier `left`. Or en acquisition axiale l'indice de colonne croît **vers la gauche
du patient** : le contour le plus à gauche de l'image est sa carotide **droite**. Les deux côtés
étaient donc intervertis, sur toute la chaîne — `areas_left_px2`, `left`,
`recommendation_left`, et la colonne « Carotide gauche » du panneau.

Le contrat, lui, était juste : `openapi.yaml` dit « Carotide gauche ». C'est le code qui mentait.

### Ce qui l'a établi

`ImageOrientationPatient` mesuré sur 40 études du jeu de données : **39 valent
`[1,0,0,0,1,0]`** (axial canonique), la dernière est une série sagittale de repérage. Sous cette
orientation, colonne croissante = +X en espace patient LPS = gauche du patient.

### Le correctif : le côté vient de la ligne médiane, pas du rang

Inverser le tri aurait suffi à remettre les deux côtés à l'endroit, et aurait laissé deux cas
faux. Un contour unique — fréquent, l'outil de mesure les compte — était attribué à la gauche
quelle que soit sa position. Et deux contours du même côté du patient étaient présentés comme
une paire gauche/droite.

`select_carotid_contours` ne rend donc plus que les deux plus grands contours, sans prétendre
à un côté ; `contour_areas` décide du côté en comparant l'abscisse du centre à la ligne
médiane. **Un côté sans contour reste à zéro plutôt que d'emprunter celui de l'autre.**

**Conséquence assumée : davantage de côtés « non mesurable ».** C'est exactement le mode
d'échec mesuré en #11 — 43,7 % des coupes avec les deux contours du même côté — qui produisait
jusqu'ici un NASCET calculé sur deux vaisseaux du même côté, sans aucun signal. Un côté non
mesurable est un résultat ; un NASCET faux n'en est pas un.

Hypothèse posée dans le code : `ImageOrientationPatient = [1,0,0,0,1,0]`, mesuré sur 39 des
40 études. Une acquisition d'orientation différente devrait transmettre la sienne — marqué
`ponytail:`, pas implémenté faute de série concernée.

**Ce que ça ne corrige pas :** #51. Le modèle reste celui que #11 a mesuré.

### Une validation de bout en bout qui ne demande pas de radiologue

Le registre opératoire porte une vérité terrain que personne n'avait exploitée : **ces patients
ont tous subi une endartériectomie carotidienne**, donc au moins une de leurs carotides était
serrée. Aucun radiologue n'est nécessaire pour s'en servir — un pipeline qui n'y trouve aucune
sténose sévère a tort.

`evaluate_model.py --nascet` fait tourner la chaîne complète (détection du cou → segmentation →
`measure_stenosis`) et confronte le résultat à ce fait. Sur **24 études**, 40 coupes chacune :

| Mesure | Valeur |
|---|---|
| Au moins un côté mesurable | 24 / 24 (100 %) |
| Les deux côtés mesurables | 19 / 24 (79,2 %) |
| NASCET maximal médian | 72,6 % |
| Atteignant le seuil chirurgical (70 %) | 13 / 24 (**54,2 %**) |

**Lecture.** Le premier chiffre objectif de bout en bout du produit. La médiane à 72,6 % est du
bon ordre, mais **près de la moitié des patients opérés ne seraient pas signalés** par le seuil
chirurgical. C'est cohérent avec #11 et ça ne le remplace pas.

**Ce que cette borne ne dit pas.** L'étiquette est faible : le registre ne dit pas quel côté a
été opéré (`DATASET.md`), l'indication opératoire ne se réduit pas à un NASCET ≥ 70 % (50-69 %
symptomatique la justifie aussi), et rien ne garantit que l'angioscanner exporté soit celui qui
a porté l'indication. C'est un plancher, pas un score.

---

## 2026-08-14 — Une jauge dit où l'on est dans le patient, sans reconstruire une seule image

### Le problème

En 2D comme en 3D, rien ne dit où l'on est dans le patient. Le curseur affiche
« Slice 312 of 571 » : un rang dans un tableau, pas une position anatomique. Sur une série
cervicale de 572 coupes, savoir si on regarde la base du crâne, la bifurcation ou la
clavicule demandait de faire défiler pour se repérer.

### La décision : une jauge géométrique, pas une coupe reconstruite

#40 laissait le choix entre une vue de repère en 3D et une simple projection 2D façon
« scout » de console. Les deux impliquent une reconstruction de pixels — a minima une coupe
sagittale rééchantillonnée à partir du volume. Choisi plus simple encore : une jauge
verticale purement géométrique (position normalisée dans la série + bande pour la plage
analysée), sans toucher un seul pixel. Justifié par l'objectif même de l'issue —
« l'ordre de grandeur, pas la précision » — et par la contrainte de cette session : aucun
environnement graphique pour vérifier visuellement qu'une reconstruction d'image est
correcte.

`SliceLocator` (`DeepBridge.Dicom/src/Layout/`) est le calcul pur : position normalisée
tête-en-haut du curseur et de la plage, plan d'acquisition (axial/sagittal/coronal/oblique)
déduit de la normale à `ImageOrientationPatient`. `DicomViewer` (code-behind, même
convention que `ChangeSlice` pour le reste de la fenêtre) place une bande et un trait dans un
petit `Canvas` de coin d'écran — pas de nouveau pattern de contrôle dessiné introduit, la
seule alternative existante (`Volume3DControl`, GL) étant hors de propos pour un rectangle.

### Le risque évité : « tête en haut » n'est pas garanti par l'indice de coupe

La vue 3D (voir plus bas, entrée du 2026-08-10) a déjà buté sur cette hypothèse : empiler par
indice plutôt que par géométrie patient a produit une orientation fausse pour au moins une
acquisition réelle. La jauge aurait pu répéter l'erreur — elle est indexée, pas
voxel-par-voxel comme `VolumePointCloudBuilder`. Corrigé en comparant
`ImagePositionPatient[2]` (coordonnée patient superieure, espace LPS) entre la première et la
dernière coupe : si elle croît avec l'indice, l'indice croissant va vers la tête, sinon vers
les pieds. La jauge s'oriente en conséquence plutôt que de supposer un sens fixe.

### Portée volontairement laissée de côté

Demande faite pendant la revue : une navigation par flèches pour changer de plan de coupe
(reconstruction multi-plan / MPR), pas seulement se repérer dans le plan déjà acquis. Ouvert
séparément en **#52** : c'est une reconstruction de pixels dans un plan différent de celui
acquis, avec un risque de rendu (miroir, mauvaise échelle) qui demande une vérification
visuelle qu'aucun environnement graphique ne permettait ici — même contrainte que #7.

### Vérification

15 tests xUnit sur `SliceLocator` (`SliceLocatorTests`) : position aux deux extrémités et au
milieu de la série selon le sens d'acquisition, plage toujours ordonnée (début ≤ fin), repli
sur « indice croît vers la tête » quand le tag géométrique manque, plan d'acquisition sur des
orientations canoniques et une oblique franche, série à une seule coupe (pas de division par
zéro). Build et 69+54 tests existants toujours verts. **Rendu non vérifié à l'écran** — même
réserve que pour #25, à confirmer en recette manuelle (#7).

Refs #40, #52, #7.

---

## 2026-08-14 — Les préférences survivent au redémarrage, l'historique clinique pas encore

### Le problème

À chaque lancement, l'application repartait de zéro : re-naviguer jusqu'au dossier parent,
re-sélectionner la série, refaire la détection du cou. Rien n'était conservé.

### Ce qui est retenu, et où

Un fichier JSON sous le profil utilisateur (`%APPDATA%\DeepBridge\preferences.json`),
`Infrastructure/Preferences/JsonPreferencesStore`, injecté dans `MainWindowViewModel` comme
`IStenosisApiClient` l'est dans `StenosisAnalysisViewModel` — testable sans toucher le
disque (`FakePreferencesStore`). Pas de schéma, pas de migration : un POCO sérialisé tel
quel, tolérant à un fichier absent ou corrompu (retombe sur des préférences vides plutôt que
de faire échouer le démarrage).

Deux listes, capées (5 dossiers, 10 études) et classées du plus récent au plus ancien :

- **Dossiers récents** — `OpenRootFolder` centralise désormais le chemin unique par lequel un
  dossier racine est ouvert (sélecteur natif, dossier récent, ou dernier dossier au
  démarrage), pour ne jamais oublier de le retenir.
- **Études récentes** — chemin, pseudonyme DICOM déjà affiché à l'écran, date d'examen, plage
  cervicale retenue. Capturées à la fermeture de la fenêtre d'analyse : c'est le seul moment
  où la plage retenue par la détection du cou est connue (#7).

Conforme à `docs/COMPLIANCE.md` #30/#25 : un chemin de dossier n'est pas une donnée de santé
(retenu sans condition) ; les études récentes sont pseudonymisées, stockées localement sous
le profil utilisateur, jamais commitées, sans identifiant au-delà du pseudonyme DICOM déjà
utilisé à l'écran.

### Ce qui reste hors périmètre

**L'historique des résultats d'analyse (NASCET/ECST, `rule_id`, `rules_version`) n'est pas
stocké.** L'issue #25 posait deux questions avant d'ouvrir cette porte : qui doit lire cet
historique (poste unique → SQLite local ; plusieurs postes → un service, donc le backend),
et si le dépôt a le droit de conserver cette donnée de santé sur la durée. Aucune des deux
n'a de réponse produit à ce jour. Ajouter SQLite maintenant serait de l'over-engineering pour
un besoin non tranché ; la décision reste donc : **on ne stocke pas**, jusqu'à ce que ces
questions le soient.

### Vérification

69 tests xUnit (`MainWindowViewModelTests`, `JsonPreferencesStoreTests`), y compris fichier
absent, JSON corrompu, dossier disparu entre deux lancements, dédoublonnage et plafond des
deux listes. Le rendu de la nouvelle section « Dossiers récents / Études récentes » dans
`MainWindow.axaml` n'a pas été vu à l'écran (même contrainte que #7 : refonte sans
environnement graphique) — à confirmer en recette manuelle.

Refs #25, #7, #30.

---

## 2026-08-14 — Le plafond de 20 Mo était une limite de transport, pas clinique

### Le problème

`StrideForBudget` (#36) décime une plage cervicale dès qu'elle dépasse ~260 coupes,
pour tenir sous les 20 Mo de `max_content_length_bytes`. Décimer coûte de la précision
en z : sauter une coupe sur deux revient à n'échantillonner la lumière que tous les
1,25 mm, sur l'exact type de lésion — une sténose serrée et courte — qu'on cherche à ne
pas rater. Le plafond datait d'une époque où le client envoyait du 512×512 ; depuis #7 il
encode en 256×256 et la plage est bornée par la détection cervicale, mais la sortie de
secours du client était restée une perte de précision silencieuse.

### La mesure, avant de trancher

Le service tourne en loopback (client et backend sur la même machine) : relever le
plafond coûte de la mémoire et du temps de parsing, pas du réseau. Mesuré avec des PNG
256×256 synthétiques (bruit + dégradé, pire cas plausible pour la compression — la
moyenne obtenue, 68,6 Ko/coupe, est déjà au-dessus des 57 Ko mesurés en pratique) encodés
en base64 et validés par `DetectStenosisRequest` (script jetable, non versionné) :

| Coupes | Corps de requête | Parse + validation Pydantic | Mémoire pic |
|---|---|---|---|
| 200 | 13,4 Mio | 47 ms | 27 Mio |
| 300 | 20,1 Mio | 55 ms | 40 Mio |
| 500 | 33,5 Mio | 71 ms | 67 Mio |
| 800 | 53,6 Mio | 173 ms | 107 Mio |
| 1 400 (série TSA la plus large documentée) | 93,8 Mio | 291 ms | 188 Mio |

Même le cas extrême — une série TSA complète de 1 400 coupes, largement au-delà de ce
qu'une plage cervicale cadrée envoie jamais — tient en moins de 300 ms et moins de 200 Mio
de mémoire additionnelle. Le timeout client (`HttpClient`, 5 minutes) et le matériel d'un
poste de travail encaissent ça sans effort.

### La décision

Plafond relevé de 20 à **128 Mio** côté service (`Settings.max_content_length_bytes`,
`backend/src/config.py`), et budget client aligné à **120 Mio**
(`StenosisAnalysisViewModel.MaxPayloadBytes`), avec la même marge d'enveloppe JSON
qu'avant. 128 Mio couvre la série la plus large mesurée (94 Mio) avec près de 35 Mio de
marge pour des PNG réels plus lourds que le pire cas synthétique.

`StrideForBudget` n'est pas retiré : c'est le filet qui protège d'une régression future
(coupes plus grandes, séries plus longues), pas le comportement nominal. Il ne devrait
plus se déclencher pour une plage cervicale normale.

### Critère d'acceptation (#45)

Une plage cervicale complète (jusqu'à ~200 coupes, dont le corps ne pèse que 13,4 Mio
mesuré) part désormais sans décimation, avec une marge confortable avant que le nouveau
plafond soit même approché.

Refs #45, #36, #7.

---

## 2026-08-12 — La vérité terrain se fabrique à deux clics par étude

### Le problème

Le verdict de la veille impose un ré-entraînement, et le ré-entraînement bute sur une seule
chose : **il n'existe aucun masque de référence**, et ceux du modèle hérité sont perdus.
138 008 coupes à annoter à la main, sans radiologue dans la boucle.

### La décision : propager plutôt qu'annoter

Une carotide est un tube — entre deux coupes de 0,625 mm, sa lumière bouge de moins d'un
millimètre. L'opérateur marque donc les deux lumières **une fois**, et `annotate.py` les suit
vers le haut et vers le bas : composante connexe dans la bande de densité de la lumière
contrastée, cherchée dans un rayon de 5 mm autour du centroïde précédent.

Aucune dépendance nouvelle : `cv2` fait la morphologie, `pydicom` la lecture. Le clic
d'amorce est une fenêtre OpenCV de vingt lignes, et `--seeds` permet de s'en passer, ce qui
rend l'outil scriptable et testable.

### Ce que la mesure a corrigé dans les seuils

Deux réglages ont été changés **parce que les données l'ont montré**, pas par principe.

**Le plancher d'aire, de 5 à 2 mm².** À 5 mm², le suivi rejetait la bonne composante
(4,8 mm²) et se rabattait sur une voisine à 7,7 mm ; le garde-fou de déplacement s'ouvrait
alors, et la propagation mourait au premier pas. Le fond du problème est métier : **une
sténose serrée donne une petite lumière**. Un plancher à 5 mm² écarte une lumière de 2,5 mm,
c'est-à-dire une sténose à 80 % — exactement le cas que le produit existe pour trouver.

**La coupe d'amorce, du milieu de la plage cervicale à son tiers supérieur.** Le milieu tombe
au niveau de la thyroïde, glande très rehaussée à laquelle la lumière se raccorde ; le tiers
supérieur en est dégagé, et des clavicules aussi.

### La dérive lente, et les deux garde-fous qui manquaient

La première version a produit des masques propres sur une trentaine de coupes, puis a glissé
sur le **voile du palais** : un arc fin traversant la ligne médiane, plus aucun rapport avec
un vaisseau. Aucun pas n'avait violé de seuil — la composante grossissait de 10 % par coupe,
et vingt coupes plus loin elle avait avalé la paroi pharyngée.

D'où deux garde-fous de plus :

- **L'aire rapportée à l'amorce** (× 4 au plus), et non seulement à la coupe précédente. Un
  seuil par pas ne borne pas une dérive graduelle.
- **La forme** : rapport d'axes ≥ 0,35 et remplissage de la boîte englobante ≥ 0,40. Une
  section de vaisseau est compacte, un voile du palais est un croissant.

Le `--self-check` rejoue les deux cas sur des images synthétiques, dont le croissant qui a
causé le défaut.

### Ce qui rend cet étiquetage différent du précédent

`annotate.py` écrit `reviewed: false`. Seul `review.py` le passe à `true`, après que
l'opérateur a parcouru des planches de contact et écarté les coupes douteuses — et un rejet
annule une approbation antérieure, puisque l'ensemble relu a changé.

**La propagation est une hypothèse de machine tant qu'un humain ne l'a pas regardée.** C'est
la seule chose qui sépare cet étiquetage de celui qui a produit le modèle qu'on remplace, et
c'est écrit dans le manifeste plutôt que dans une consigne.

Sur l'étude d'essai : 32 coupes étiquetées, 5 écartées à la relecture, quatre arrêts tous
justifiés par une raison inscrite au manifeste.

### Réorganisation

`backend/training/` revient, et tient cette fois ce que son nom annonce : `dicom_series.py`
(accès au dataset), `evaluate_model.py` (ex `tools/model-eval.py`), `annotate.py`,
`review.py`. Le portage de la détection cervicale avait deux consommateurs — le dupliquer
était le début d'une dérive. `backend/tools/` garde ce qui ne concerne pas le modèle.

### L'amorçage automatique a été tenté, et il échoue

Supprimer le clic aurait supprimé la campagne d'annotation *et* rendu le U-Net inutile —
c'était la piste la plus rentable, donc elle a été essayée avant tout le reste.

**Par symétrie** : chercher la paire de lumières rondes en miroir de la ligne médiane. 9
paires trouvées sur 10 études, presque toutes fausses — ce sont les **artères vertébrales**,
logées dans les foramens transverses, donc bien plus symétriques que des carotides qui
serpentent. **Par contrainte antérieure** ensuite, les vertébrales longeant le corps
vertébral : 7/10, et le doute persiste sur les paires retenues.

**La géométrie ne distingue pas une carotide d'une vertébrale.** C'est le mur exact sur
lequel bute le U-Net — deux méthodes sans rien de commun, la même confusion anatomique.

L'amorce automatique reste donc une **proposition** : pré-affichée, validée d'une touche ou
corrigée d'un clic, et le manifeste enregistre lequel des deux s'est produit. Deux clics
achètent le seul jugement que rien ici ne sait produire.

Conséquence écrite noir sur blanc dans `MODEL.md` : **un échantillon de masques doit être
validé par un radiologue avant tout entraînement**. Un jeu amorcé sur les vertébrales
apprendrait au modèle à se tromper avec constance. Personne dans l'équipe n'est radiologue.

### La chaîne est complète, et elle dit la vérité sur elle-même

`dataset.py` et `train.py` ferment la boucle. Le découpage train/val/test se fait **par
patient, jamais par coupe** — deux coupes adjacentes sont quasi identiques, les répartir des
deux côtés fabriquerait un score de validation flatteur et faux.

Une seconde règle est apparue à la relecture : **une coupe n'entre que si les deux carotides
y sont étiquetées**. La propagation s'arrête rarement au même niveau des deux côtés, et une
coupe à moitié étiquetée apprend au modèle que la carotide non masquée est du fond — un faux
négatif enseigné, sur l'objet même qu'il doit trouver. Sur l'étude la plus longue, 285 coupes
propagées tombent à 103 utilisables. C'est cher, et c'est juste.

Trois études annotées en démonstration, chaîne exécutée de bout en bout : **Dice 0,000** sur
le jeu de test. C'est le résultat attendu de 30 coupes issues d'un seul patient, et c'est
surtout la démonstration que la métrique ne ment pas — elle rapporte 66 lumières manquées
sur 66, là où l'exactitude affiche 99,9 % en prédisant du fond partout. Le modèle d'essai
n'a pas été conservé.

### Le discriminant qui manquait : la densité

Deux études sur cinq n'ont pas pu être annotées : patient tourné, amas artère / veine /
branche externe indiscernable. Les écarter plutôt que deviner est cohérent avec le reste,
mais biaise le jeu vers les anatomies faciles.

Ce qui a débloqué les autres : **ces acquisitions sont en phase artérielle**. La carotide est
opacifiée, la jugulaire voisine ne l'est pas encore. Ni la forme ni la symétrie ne séparent
les deux ; une densité médiane de 300 HU contre 180 HU le fait sans ambiguïté.
`--candidates` rend donc l'aire *et* la densité de chaque lumière, et `--pick i,j` en désigne
deux — l'annotation devient pilotable sans interface graphique.

---

## 2026-08-12 — Le U-Net hérité est mesuré, et il ne tient pas

### Le problème

Tout ce que le produit affiche — aires de lumière, NASCET, ECST, conduite à tenir — sort du
masque du U-Net hérité. Les formules sont testées et justes ; **la mesure qui les alimente
n'avait jamais été évaluée**. Un masque faux produit trois résultats faux sans le moindre
signal d'erreur.

### Le notebook d'entraînement n'entraînait rien

Le seul artefact censé documenter le modèle était `backend/training/train_unet.ipynb`. Ses
neuf cellules relues : **ni chargement de données, ni annotation, ni découpage train/val/test,
ni `model.fit`**. Ce qu'il contenait était du code déjà présent dans `src/`, en trois copies
plus anciennes — dont le tri gauche/droite par abscisse seule, précisément le défaut corrigé
par #46, et une formule de sténose (moyenne de `1 - sqrt(A_i/A_max)`) sans fondement
clinique.

**Il a été supprimé**, avec `backend/training/` et les dépendances `jupyter`/`matplotlib`.
Garder un notebook qui ne documente pas ce que son nom annonce et duplique du métier testé,
hors des couches et hors des tests, coûte plus qu'il ne rapporte.

La provenance du modèle a donc été lue **dans le fichier de poids lui-même**, seule source
restante : perte `weighted_binary_crossentropy` (donc calculée contre des masques annotés) et
poids d'optimiseur sérialisés (donc écrits après un `fit()` réel). **Le modèle hérité est
supervisé** — ce qui tranche la question posée par Gregory Galli. Mais les annotations, les
images et le découpage n'ont laissé aucune trace : son entraînement n'est pas reprenable.

### Ce qui remplace le notebook

`backend/training/evaluate_model.py`, même convention que `tools/dataset-linkage.py` : un
script hors service, rejouable, qui ne sort que des agrégats et alimente un document. Il
**réutilise le pipeline de production** (`src/infrastructure/ml/`) au lieu de le redupliquer,
qui était le défaut du notebook : ce qui est mesuré est ce que le service exécute.

Deux points de fidélité qui ont demandé du travail plutôt qu'une approximation :

- La **plage cervicale** est celle que le produit analyse. Une première version prenait les
  60 % médians de la série ; les overlays ont montré des coupes intracrâniennes et
  thoraciques, que le client n'envoie jamais. `NeckDetectionService` est donc porté en Python
  avec ses seuils calibrés. La logique de sélection est séparée de la lecture des pixels,
  exactement comme le C# la sépare, et se rejoue sur une courbe synthétique — c'est le
  `--self-check`.
- La **bilatéralité** exige une marge de 10 px autour de la ligne médiane. Sans elle, un
  contour posé sur le rachis comptait comme un côté et gonflait le résultat.

### Faute de vérité terrain, des propriétés structurelles

Ni Dice ni IoU : le dataset ne contient aucun masque de référence, et en annoter demande un
radiologue. L'outil mesure donc ce qu'un masque carotidien doit respecter et dont la
violation casse NASCET : bilatéralité, plausibilité du calibre, taux de détection.

### Le résultat, sur 19 études et 380 coupes

Sur le fenêtrage angiographique dédié aux carotides : **29,7 % de coupes correctement
bilatérales, contre 43,7 % où les deux contours sont du même côté du patient** — et NASCET
est calculé dessus sans avertissement. Diamètre équivalent médian de 10,21 mm, là où une
carotide interne mesure 4 à 7 mm ; moins d'un tiers des contours tombent dans une fourchette
large de 3 à 9 mm. Changer de fenêtrage fait passer la bilatéralité de 29,7 % à 50,0 % : le
modèle segmente des niveaux de gris, pas des vaisseaux.

La revue visuelle d'un échantillon pré-spécifié (n = 18) donne **2 corrects, 4 partiels,
12 faux**, et quatre familles d'erreur répétées : corps vertébral et canal médullaire,
artefacts dentaires, artères vertébrales prises pour les carotides, absences de détection.

### La décision

**Les pourcentages affichés ne sont pas exploitables, et un ré-entraînement est nécessaire.**
Aucun réglage de post-traitement ne rattrape cela : `select_carotid_contours` ne peut pas
retrouver une carotide absente du masque, ni écarter un corps vertébral qui en est
légitimement la plus grande tache. La correction est en amont, et elle demande un outil
d'étiquetage — issue séparée.

Le chiffre, l'échantillon et les modes d'échec sont dans [`MODEL.md`](MODEL.md), pendant de
`DATASET.md` : les données ont leur fiche, le modèle a la sienne.

Ce qui reste vrai : NASCET/ECST et la table de règles sont justes et testés. Le jour où le
masque sera fiable, rien en aval n'est à refaire.

---

## 2026-08-11 — L'analyse n'a plus de bouton, et les carotides se voient

### Le problème

L'interface demandait trois gestes avant de montrer quoi que ce soit : « Localiser le cou »,
puis « Analyser les carotides », puis deux index à saisir dans 572 coupes. Et rien ne montrait
jamais **où** sont les carotides — il fallait lire des pourcentages et faire soi-même le lien
avec l'image.

Les trois gestes ont un fond commun : ce sont des étapes internes du logiciel, exposées à
l'utilisateur comme si c'étaient des décisions. La région cervicale n'est pas ce qu'un
chirurgien cherche, c'est la fenêtre dans laquelle le modèle sait travailler. Choisir deux
index dans 572 coupes est un travail que le logiciel sait faire, délégué à l'humain. Un
bouton qu'on sait devoir appuyer à chaque fois n'ajoute aucune décision : il ajoute un geste.

### La décision

**Tout part à l'ouverture de l'étude, et aucune des étapes n'est nommée dans l'interface.**
`OnOpened` lance la chaîne région cervicale → segmentation → mesures ; la coupe, elle, est
déjà à l'écran. La détection tourne dans `Task.Run` et non sur le thread UI : l'exigence
n'est pas seulement que ça marche, c'est que le curseur de coupes réponde pendant ce temps.

`NeckDetectionService` devient un appel interne. `NeckDetectionDialog`, son ViewModel et le
bouton qui l'ouvrait sont **supprimés** — la boîte de dialogue n'existait que pour montrer
une étape qui n'a plus à être montrée. « Analyser les carotides » devient « Relancer
l'analyse » : le chemin de correction après rectification manuelle de la plage, plus le
chemin normal.

### Contour rouge, pas aplat

Le masque revenait en niveaux de gris à 40 % d'opacité, donc quasi invisible. Le teinter en
rouge posait une question que l'issue laissait ouverte : aplat ou contour ?

**Contour.** Un aplat, même translucide, recouvre la paroi dont le praticien juge
l'épaisseur — c'est précisément ce qu'il regarde. Le contour, lui, est opaque : il n'a rien
à laisser voir au travers, et l'atténuer ne le rendrait que douteux.

L'extraction du contour est du calcul pur, donc elle vit dans `DeepBridge.Dicom`
(`MaskOutline`) et non dans le convertisseur Avalonia, qui ne fait plus que peindre. Un
pixel est sur le contour s'il appartient au masque et qu'un de ses quatre voisins n'y est
pas ; **le bord de l'image compte comme extérieur**, sans quoi une carotide coupée par le
cadre donnerait un contour ouvert.

### Le loopback devient du code, pas une phrase

`docs/COMPLIANCE.md` §4 conditionnait l'analyse automatique à un service local. C'est
maintenant `StenosisApi.IsLoopback`, et `Uri.IsLoopback` fait le travail — il couvre
`localhost`, `127.0.0.1` et `::1` sans qu'on écrive une liste. Hors loopback, l'analyse ne
part pas seule et le panneau dit pourquoi ; « Relancer l'analyse » reste disponible, et
c'est alors un acte explicite de l'utilisateur.

Une URL illisible est traitée comme non-loopback : le doute ne s'interprète pas en faveur
de l'envoi.

### Le gel au démarrage : la série se lisait sur le thread UI

L'application paraissait plantée à l'ouverture d'une étude. La cause n'était pas l'analyse
mais **la lecture de la série, faite dans le constructeur de la fenêtre** : 500 à 1400
fichiers DICOM parsés sur le thread UI, avant que la fenêtre existe. Aucun voile d'attente
ne pouvait s'afficher, puisque rien n'était encore à l'écran.

Le constructeur ne fait plus que câbler. `OnOpened` enchaîne lecture puis analyse, la
lecture passant par `Task.Run`. Un seul `CancellationTokenSource` couvre la vie de la
fenêtre : fermer l'étude annule ce qui tourne, lecture comprise.

L'attente est rendue par un **squelette** — la forme de ce qui va s'afficher, colonne
d'outils, coupe, panneau à deux carotides — et non par un sablier. Il pulse pour dire que
ça travaille, sans afficher une progression qu'on ne connaît pas. Le panneau carotides a le
sien pendant l'inférence : il ne saute plus d'un vide à un résultat.

### Le nombre de coupes n'est plus une question posée à l'utilisateur

Le client mesurait la charge utile et, au-dessus du plafond de 20 Mo, rendait la main :
« réduisez la plage ». C'est le même défaut que les boutons — un travail que le logiciel
sait faire, délégué à l'humain, et cette fois au milieu d'un examen.

`StrideForBudget` calcule le pas d'échantillonnage qui fait tenir la plage sous le plafond,
et l'analyse part. **Décimer plutôt que tronquer** : la couverture anatomique reste entière
de bout en bout, seule la densité en z baisse. Une sténose fait plusieurs millimètres de
long, une coupe 0,625 mm — le compromis est du bon côté. L'échantillonnage est dit dans les
avertissements, jamais tu.

Le pas est vérifié et non supposé : les PNG ne pèsent pas tous pareil, donc le premier pas
calculé sur la moyenne est réessayé jusqu'à ce que la charge réelle tienne.

**Ce n'est pas la bonne réponse, c'est la réponse disponible côté client.** La bonne serait
que le service accepte la plage entière — le plafond de 20 Mo est une limite de transport,
pas une limite clinique, et décimer coûte de la précision en z. Suivi en #45.

### « Ça ne doit jamais échouer » : ce qui est tenable, et ce qui ne l'est pas

Ce qui est tenable, et qui est fait : **les échecs transitoires ne se voient plus**. Un
service qui démarre, un modèle qui se charge, un réseau qui hoquette — trois tentatives
espacées, et le praticien ne voit qu'un message d'attente. Seuls 5xx, indisponibilité et
délai sont réessayés : une requête invalide ne deviendra pas valide en la répétant.

Ce qui n'est pas tenable : promettre qu'aucun échec ne s'affichera jamais. Un service
éteint, une série sans `PixelSpacing`, un modèle absent — ces cas existent, et les taire
laisserait un panneau vide sans explication devant quelqu'un qui décide d'une opération.
**Un écran muet est plus dangereux qu'un message d'échec.** Ils restent donc dits, et
c'est le seul cas où un bouton d'analyse apparaît.

### Le bouton n'existe que quand il y a quelque chose à décider

« Relancer l'analyse » a été retiré. La question posée en revue était la bonne : à quoi
sert-il ? Sur le chemin normal, à rien — la plage est trouvée par le logiciel, le nombre de
coupes aussi, et rien ne reste à arbitrer. Un bouton qui ne porte aucune décision n'est
qu'un geste de plus, c'est-à-dire le défaut que cette issue corrige.

Il ne subsiste qu'un « Réessayer l'analyse », lié à `CanRetry`, invisible par défaut. Il
apparaît dans deux cas seulement : un échec définitif, ou un service non local dont l'envoi
demande l'accord explicite de l'utilisateur (§4 de `COMPLIANCE.md`).

### La recette a trouvé le défaut, et il était à la même frontière que les précédents

Premier lancement réel : **l'application tombe** dès qu'on bouge le curseur de coupes.

```
System.NotSupportedException: CopyPixels is not supported for this bitmap type
   at Avalonia.Media.Imaging.Bitmap.CopyPixels(...)
   at AvaloniaBitmapConverter.DecodeMaskAsRedOutline(...)
```

Un `Bitmap` décodé par Skia depuis un flux **ne se lit pas**. C'est la troisième fois que ce
dépôt se cogne à la même arête : le redimensionnement rejeté sur un `WriteableBitmap` source,
le rendu GL jamais exécuté, et maintenant ceci. Le trait commun reste celui déjà écrit le
2026-08-11 — un test remplace la plateforme par une hypothèse sur son comportement, donc ne
peut pas voir que l'hypothèse est fausse.

La correction : `WriteableBitmap.Decode`, qui rend un bitmap verrouillable, puis lecture par
`Lock()`. Le nombre d'octets par pixel se déduit de `RowBytes / width` plutôt que d'un format
supposé — le décodeur choisit le sien, et sur un masque binaire la valeur du premier octet
tranche dans tous les formats plausibles.

**Le vrai défaut n'était pas le décodage.** Une exception dans `UpdateMaskOverlay` a fait
tomber l'application entière, et ce chemin est appelé **à chaque déplacement du curseur**.
Un calque indécodable retire maintenant le calque et le dit ; les mesures du panneau, elles,
restent affichées et valides. Un incident d'affichage ne doit pas emporter l'examen en cours.

### Ce que l'automatisme obligeait à traiter

- **Annulation.** Fermer l'étude annule ce qui tourne (`OnClosed`), et une relance annule la
  passe précédente. Sans ça, deux inférences se disputeraient la même fenêtre.
- **Échec.** Une analyse que personne n'a déclenchée ne peut pas échouer en silence : le
  panneau dit ce qui a manqué et invite à relancer.
- **Coupes hors plage.** Une coupe non analysée le dit désormais, au lieu de laisser un
  masque absent passer pour une absence de carotide.

### Vérifié

- `dotnet build -warnaserror`, `dotnet format --verify-no-changes` : propres.
- `dotnet test` : **98 tests**, dont 17 nouveaux — le contour (carré plein creusé, masque
  touchant le bord, masque vide, dimensions incohérentes), la règle de loopback
  (`localhost`, `127.0.0.1`, `::1`, hôtes distants, URL illisible) et le budget de coupes
  (sous plafond, au-dessus, séries de 200 à 1400 coupes, plage vide, plafond nul).

### Non vérifié

- **Le lancement réel a été fait, et il a trouvé un crash** (ci-dessus). Mais depuis la
  correction, **rien n'a été revu à l'écran** : ni le contour rouge sur une vraie coupe, ni
  le squelette d'attente, ni la réactivité du curseur pendant la détection. Le gel au
  démarrage a une cause identifiée dans le code — la lecture sur le thread UI — mais sa
  disparition n'est pas constatée.
- Aucun test ne couvre `DecodeMaskAsRedOutline` : il faudrait Avalonia en mode headless
  pour exercer le décodeur Skia. `MaskOutline`, la partie pure, est testée ; la frontière
  avec la plateforme, non. C'est la troisième fois qu'un défaut naît là.
- Les tentatives automatiques n'ont pas été éprouvées contre un vrai service défaillant :
  la classification transitoire / définitif est raisonnée, pas mesurée.
- La décimation n'a jamais tourné sur une série réelle : aucun cas n'a dépassé le plafond
  pendant les essais, la plage cervicale étant déjà bornée par la détection.
- Le coût d'une inférence par étude ouverte n'est pas mesuré. L'issue le demandait ; la vue
  ne l'attend jamais, mais le chiffre reste à prendre.
- Le seuil de binarisation du masque (128) suppose un masque revenant en 0/255. Vrai sur ce
  que le service renvoie aujourd'hui, non vérifié contre un masque à valeurs continues.

---

## 2026-08-11 — Le cadre réglementaire posé, sur deux régimes plutôt qu'un

### Le problème

#30, #32 et #36 attendaient toutes la même réponse : a-t-on le droit d'écrire ces données
sur disque, contre quoi authentifier, et peut-on envoyer des coupes sans que l'utilisateur
l'ait demandé ? Faute de cadre écrit, chacune arbitrait dans son coin — ou ne pouvait pas
avancer.

Une première version de la note a répondu pour le seul cadre pédagogique. C'était le
mauvais périmètre : **l'outil est destiné aux hôpitaux de Nice, sur données réelles.** Une
note qui ne raisonne que sur aujourd'hui autorise précisément les raccourcis qui coûtent
cher demain.

### Ce que la mesure a corrigé

#31 partait du constat « le nom du patient s'affiche, les études ne sont donc pas
anonymes ». `docs/DATASET.md` avait déjà mesuré l'inverse sur la forme : `PatientName` vaut
`CT_<PatientID>`, `PatientBirthDate` est vide. Ce qui s'affiche est un pseudonyme. La
conclusion tient quand même — pseudonymisé reste une donnée personnelle — mais elle tient
pour une autre raison que celle écrite dans l'issue.

Le vrai porteur de ré-identification est ailleurs, et son nom affirmait le contraire :
`BaseCarotideAnonymisée.xlsx` contient la date de naissance complète et la date
d'intervention. Date de naissance + date d'acte + établissement ré-identifie en pratique.
**Le fichier est pseudonymisé, pas anonymisé.**

### La décision

`docs/COMPLIANCE.md` sépare un **régime A** (pédagogique, aujourd'hui) d'un **régime B**
(déploiement CHU, données réelles), et ne cherche à répondre qu'à une question :
**quelles décisions peut-on remettre à plus tard sans se piéger ?**

Le critère retenu n'est pas « est-ce exigé aujourd'hui » mais **« est-ce qu'attendre coûte
plus cher que faire »**. Un écran de connexion s'ajoute en une journée : reportable. Un
journal d'audit qui pendant un an n'a enregistré personne ne se répare pas rétroactivement,
les entrées passées sont perdues : **non reportable**. Seules quatre choses tombent du bon
côté de cette ligne — la qualification dispositif médical, la traçabilité portant une
identité d'opérateur, le traitement de tout champ d'identité DICOM comme identifiant, et la
mesure de fiabilité du modèle (#11).

Deux critères restent structurants parce qu'ils sont *vérifiables dans le code* :

**Le loopback est la frontière.** Envoyer des coupes à un service qui écoute sur
`127.0.0.1` ne divulgue rien. C'est ce qui rend l'analyse automatique de #36 acceptable
sans acte explicite — et ce qui la conditionne, puisque le raisonnement tombe dès que
`DEEPBRIDGE_API_URL` pointe ailleurs. Cette frontière **survit au changement de régime** :
c'est la même qui sépare « le poste analyse localement » de « des images partent sur le
réseau de l'établissement ».

**L'HDS vise l'hébergement pour compte de tiers.** Un fichier écrit sur le poste de son
propre utilisateur n'en est pas un ; le stockage local de #30/#25 ne déclenche aucune
certification. Un service que *nous* exploiterions pour le CHU, si. D'où une conséquence de
conception : le produit ne doit pas rendre cette troisième situation inévitable.

### Le circuit d'imagerie change la cible du produit

L'application demande aujourd'hui de désigner un dossier, puis une série parmi une
vingtaine. **Ce geste n'existe pas à l'hôpital** : les images vivent dans un PACS, alimenté
par le scanner, et le clinicien ouvre une étude en contexte depuis le PACS ou le DPI — il
ne voit jamais un `.dcm`. Un outil tiers s'y branche par DICOM Q/R ou DICOMweb, et ne compte
que si ses résultats **repartent dans le dossier** (DICOM SR, capture secondaire, GSPS).

Trois conséquences, dont une qui tranche une question ouverte :

- Le sélecteur de dossier est un artefact du régime A ; #15 a raison de partir du flux de
  travail plutôt que de l'arborescence.
- Le choix de la série doit être automatique — la règle `SeriesDescription` commençant par
  `TSA` est déjà connue et écrite.
- **L'historique des analyses n'a pas à vivre dans une base à nous** : en cible il vit dans
  le PACS et le dossier patient. C'est l'argument décisif contre SQLite pour le point 3 de
  #25, et il ne vient ni de l'effectif ni du RGPD, mais de l'existence d'une source de
  vérité ailleurs.

### Ce que les issues deviennent

**#32 ne rétrécit pas, elle se coupe en deux.** En régime A, un compte local avec mot de
passe donnerait l'apparence d'un contrôle d'accès sans en être un — le dataset reste lisible
dans le système de fichiers à côté. En régime B l'authentification nominative est
obligatoire et se décide avec la DSI. Reste donc à faire maintenant la seule moitié non
reportable : **le journal d'accès, portant une identité d'opérateur dès la première ligne
écrite.** Sa dépendance à #31 est levée.

**#25** se découpe comme elle le proposait : préférences d'interface sans condition,
historique de résultats sous conditions (local au profil, purgeable, jamais commité),
historique partagé hors périmètre. Le « dernier dossier ouvert » reste bon à livrer bien
qu'il disparaisse en régime B : quelques lignes, utile tous les jours d'ici la soutenance,
et aucune dette au moment où l'entrée deviendra une worklist.

### Vérifié

- Les constats de statut des données sont repris de `docs/DATASET.md`, lui-même produit par
  `backend/tools/dataset-linkage.py` et rejouable.
- Aucune donnée patient n'entre dans la note : elle décrit des colonnes et des tags, jamais
  des valeurs.

### Non vérifié

- **Le régime B tout entier est une projection.** Ni calendrier, ni responsable de
  traitement, ni décision sur le marquage CE ne sont établis. La note le dit et liste ces
  points comme à confirmer plutôt que de les supposer.
- **Le §4.5 décrit le standard, pas l'installation du CHU.** PACS, DICOMweb, DPI, renvoi en
  DICOM SR : rien n'a été confirmé par leur DSI. À faire avant d'en tirer une architecture.
- Base légale, périmètre de la convention CHU ↔ université, responsable de traitement
  actuel : ces faits ne sont pas dans le dépôt et ne peuvent pas en sortir.
- La qualification MDR n'a pas été instruite auprès d'un organisme notifié. Le projet s'en
  tient à ne pas prétendre au statut de dispositif médical et à garder le `disclaimer` non
  contournable.
- La condition « loopback » est écrite, pas encore tenue par du code — c'est à #36 de
  l'implémenter.

---

## 2026-08-11 — `pixel_spacing_mm` décrit les images envoyées, pas la grille du scanner

### Le problème

Les aires de lumière sont comptées sur le masque du modèle, qui travaille en 256²
(`AI_API_IMG_WIDTH`/`_HEIGHT`). `lumen_diameters_mm` les convertissait avec le
`PixelSpacing` du tag DICOM (0028,0030), c'est-à-dire l'échelle de la grille 512²
d'acquisition. Une aire comptée dans une grille, une échelle prise dans une autre :
facteur 2 en linéaire, 4 en surface. NASCET et ECST n'en souffrent pas — ce sont des
rapports de diamètres, l'échelle s'y simplifie, et c'est exactement ce qui a masqué le
défaut. **Les diamètres absolus, eux, sortaient divisés par deux**, et un seuil exprimé en
millimètres appliqué à `d_stenosis_mm` aurait conclu à tort.

### La piste de l'issue ne tenait pas contre le code

#34 proposait de rapporter le rapport d'échelle côté service : `segment()` connaît la
taille d'entrée et la taille de travail, donc leur rapport, et l'information reste là où
elle existe plutôt que de dépendre de la bonne foi du client. Sauf que depuis #7 le client
encode déjà en 256×256 pour ne plus dépasser la limite de 20 Mo : **la taille d'entrée du
service *est* sa taille de travail**, le rapport calculé vaut 1, et cette correction seule
n'aurait rien déplacé. La résolution d'acquisition est détruite par le client avant même
que la requête parte ; aucune correction interne au service ne peut la retrouver.

### La décision

La responsabilité est coupée là où chaque côté sait quelque chose, en deux moitiés dont
aucune ne suffit seule.

**Le contrat redéfinit `pixel_spacing_mm` : l'échelle des images envoyées, en mm par
pixel.** Ni champ, ni type, ni obligation ne changent — la définition, si. Le client est
le seul à connaître à la fois la grille d'origine et la résolution qu'il émet, donc c'est
lui qui applique le rapport (× 512 / 256 sur une série 512²). Un service ne peut pas
deviner ce qu'un client a jeté.

**Le service, lui, convertit de la grille des images reçues vers celle de son masque.**
C'est la moitié de l'option 2 qui est implémentable, et elle a sa raison propre : 256 est
un réglage (`AI_API_IMG_WIDTH`), pas une constante. Le jour où il change, les millimètres
suivent au lieu de se décaler en silence. Le port remonte le rapport avec les aires, le
cas d'usage l'applique au spacing reçu ; le domaine, lui, ne connaît toujours qu'une
échelle et des aires.

Écarté : rétablir l'envoi en 512² pour que le service calcule le rapport lui-même — cela
ramène les 23 Mo et le 413 que #7 venait de fermer. Écarté aussi : ne corriger que le
client — le service continuerait de supposer que ses 256 sont ceux de tout le monde.

Les `areas_{left,right}_px2` restent dans la grille du masque. Elles sont renvoyées à côté
des `masks` qu'elles mesurent : les mettre à une autre échelle aurait rendu incohérentes
deux valeurs voisines de la même réponse.

### Le test qui manquait

Les tests de `stenosis.py` partent d'aires déjà en pixels : ils ne peuvent pas voir que le
masque et le spacing ne parlent pas de la même grille. `test_pixel_to_mm.py` part d'un
masque synthétique — une lumière carrée par carotide, dont l'aire de contour vaut
exactement (côté − 1)² — sur des coupes 512² de spacing connu, et vérifie le diamètre
attendu en millimètres jusqu'à `SideMeasurement`. Il échoue sans le correctif.

### Vérifié

- `pytest` : **102 tests**, dont le nouveau ; `ruff check`, `ruff format --check` et
  `mypy` propres. `dotnet test` : **67 tests**.
- Le nouveau test rendait bien le diamètre de moitié avant correction (vérifié en
  réappliquant l'ancien code).
- Client C# régénéré (`nswag run contracts/nswag.json`) : seuls les commentaires de
  documentation diffèrent, le schéma est inchangé — `test_contract.py` reste vert.

### Non vérifié

Aucun objet de diamètre connu n'a été mesuré. Ce qui est démontré, c'est la cohérence
interne de la chaîne masque → millimètres, pas la justesse clinique du résultat : un
fantôme ou une mesure de référence sur une série réelle reste à faire avant de traiter ces
millimètres comme un chiffre opposable. Rien n'a été revu à l'écran non plus. Enfin, une
requête mêlant des coupes de résolutions différentes prendrait l'échelle de la dernière
décodée (marqué `ponytail:` dans `segmenter.py`) ; aucun client ne le fait aujourd'hui.

---

## 2026-08-11 — La recette manuelle, ou ce qu'aucun test ne pouvait voir

### Le problème

La refonte des 2026-08-03/04 s'est faite sans environnement graphique ni dataset.
Compilation, formatage et 59 tests verts — mais rien n'avait jamais été affiché à l'écran.
La recette manuelle de #7 a été passée sur une série de 572 coupes.

Six défauts sont apparus, et ils ont un trait commun qui vaut plus que leur liste :
**tous vivent à la frontière entre le code et une plateforme.** Pilote OpenGL, test de
survol d'Avalonia, redimensionnement Skia, limite HTTP du service. Aucune suite de tests
ne les voit, parce qu'un test remplace précisément la plateforme par une hypothèse sur
son comportement. Le seul instrument qui les détecte est un écran.

### Trois corrections qui portent une décision

**Les voxels sont placés par la géométrie que la coupe porte, plus par leur index.** La
vue 3D couchait le patient sur le côté : le volume était empilé sur Z alors que la caméra
a Y en haut. Corriger l'axe suffisait pour cette série et était faux pour toute autre — la
correction supposait des coupes transverses, c'est-à-dire exactement l'hypothèse qui posait
problème. `ImageOrientationPatient` (0020,0037) et `ImagePositionPatient` (0020,0032),
jusqu'ici jamais lus, donnent la position réelle de chaque pixel. L'espace patient DICOM
est défini contre le patient et non contre l'acquisition : +Z est la tête *par définition*.
Axial, sagittal, coronal et oblique sortent donc tous à l'endroit sans qu'aucune convention
sur « l'axe des coupes » n'intervienne.

Le piège, au passage : mettre la tête en haut demande d'échanger deux axes, et **échanger
deux axes produit une image miroir**. Sur un logiciel dont le travail est de distinguer la
carotide gauche de la droite, ce n'est pas cosmétique. Un troisième axe est négativé pour
conserver l'orientation, et un test échoue si on le retire.

**Une sentinelle ne peut pas vivre dans le domaine des valeurs légales.** `-1` signifiait
« prends le fenêtrage de la coupe » dans le moteur de rendu — mais -1 HU est un centre de
fenêtre parfaitement valide, et le curseur avait `Minimum="-1"`. Tout préréglage négatif
était donc écrasé deux fois : clampé par le curseur, puis réinterprété comme « valeur par
défaut ». Le préréglage Poumon, centre -600, ne pouvait pas fonctionner. Sentinelle
remplacée par `null`, bornes portées à la plage Hounsfield utile.

**Le client encode à la résolution de travail du service.** Une plage cervicale de 156
coupes pesait 23 Mo contre 20 de plafond. Le service redimensionne pourtant chaque coupe en
256×256 avant l'inférence : le 512×512 payait quatre fois le prix de pixels jetés à
l'arrivée. La réduction se fait sur les octets en niveaux de gris, par moyenne de bloc et
non par plus proche voisin — une lumière carotidienne fait quelques pixels de large, et
échantillonner un pixel sur deux peut la perdre entre deux lignes.

### Les trois autres

`glUniformMatrix4fv` était appelé avec `transpose=true`. System.Numerics écrit ses matrices
en convention ligne, GLSL les lit en convention colonne : poser les lignes dans un envoi
colonne-major produit déjà la transposée voulue, et `transpose=true` annulait cette
conversion. GLES 2.0 rejette de surcroît `transpose=true` (INVALID_VALUE) : les uniformes
n'étaient jamais posées, et rien ne pouvait s'afficher.

Un `OpenGlControlBase` dessine sur une surface GL, pas dans la scène Avalonia. Le test de
survol suit la géométrie dessinée, n'en trouve aucune, et traite le contrôle comme un trou
par lequel tous les événements pointeur passaient : la caméra orbitale était inatteignable.

L'encodage PNG de la plage tenait le thread UI, et les deux `NumericUpDown` de la plage de
coupes n'étaient reliés à aucun gestionnaire — les modifier n'avait aucun effet.

### Ce que la lecture du code a trouvé, que l'écran ne montrait pas

Les aires de lumière sont mesurées sur le masque 256² du modèle, puis converties avec le
`pixel_spacing` de la grille 512² d'origine. **Les diamètres absolus en mm sont
sous-estimés d'un facteur 2.** NASCET et ECST n'en souffrent pas, ce sont des rapports où
le facteur se simplifie — ce qui est précisément ce qui a masqué le défaut. Non corrigé
dans la foulée : cela déplace des valeurs cliniques et aucun test ne couvre la conversion
pixels → mm de bout en bout. Ouvert en #34.

### Le verdict d'ergonomie, et l'arbitrage qui en sort

Le fond n'est pas la mise en page : **l'application expose son pipeline au lieu de
l'intention clinique**. « Localiser le cou », « De/À », « Analyser les carotides » sont les
étapes internes du traitement offertes comme autant de boutons. La région cervicale n'est
pas ce que cherche un praticien, et choisir deux index dans 572 coupes est un travail que
le logiciel sait faire.

Décision retenue : **tout est automatique à l'ouverture de l'étude, sans aucun bouton.** Un
bouton dont on sait qu'on l'appuiera toujours n'ajoute pas une décision, il ajoute un
geste. La coupe s'affiche immédiatement et reste manipulable ; la chaîne détection →
segmentation → mesures travaille derrière et se pose quand elle est prête. Effet de bord :
la plage par défaut cesse d'être « toute la série », donc le dépassement de taille
disparaît structurellement. Ce que l'automatisme oblige en retour à traiter — annuler
l'analyse quand on change d'étude, ne jamais laisser un panneau vide et muet en cas
d'échec, assumer un envoi de données patient sans acte explicite — est écrit dans #36.

Douze issues sont ouvertes à la suite de cette recette, de la persistance au cadre
réglementaire. **#31 (RGPD / HDS) est posée en préalable à tout stockage** : le choix de
l'hébergement et du chiffrement découle du cadre, et se rattrape mal une fois les données
dedans.

### Vérifié

- 67 tests, dont les trois orientations d'acquisition, l'absence de miroir, la borne du
  nuage de points et le rééchantillonnage.
- À l'écran, sur une série de 572 coupes : console propre au lancement, analyse aboutie,
  vue 3D affichée, caméra orbitale répondant à la souris.

### Non vérifié

Le placement par géométrie DICOM n'a été vu à l'écran sur aucune série non transverse — le
dataset n'en contient pas. Les tests couvrent le calcul, pas le rendu.

---

## 2026-08-10 — Le compilateur garde la frontière, il ne la commente plus

### Ce qui a été reproché, et à raison

La veille, `Domain` et `Infrastructure` vivaient dans le même projet C#, avec l'argument
« on scindera le jour où quelqu'un l'enfreindra ». Objection reçue en revue : créer un second
projet coûte quelques minutes, attendre l'infraction coûte l'infraction. Une règle qui ne
protège qu'après le premier accident n'est pas une protection.

### Ce qui a changé

Le client est découpé en **deux projets, et la frontière est tenue par le compilateur** :

- `DeepBridge.Dicom` — `Models`, `Imaging`, `Neck`, `Volume`. **Aucun `PackageReference`.**
- `DeepBridge.Desktop` — Avalonia, EvilDICOM, et `src/Infrastructure/` où vivent les trois
  adaptateurs vers le dehors : `Api` (HTTP), `Reading` (DICOM sur disque), `Rendering` (GL).

Vérifié en le cassant volontairement : un `using EvilDICOM.Core;` ajouté dans le calcul pur
produit `error CS0246`, pas une remarque de relecture. La ligne a été retirée aussitôt.

**Pourquoi deux et pas trois.** `Reading` a d'abord reçu son propre projet, par symétrie avec
le `domain`/`application`/`infrastructure` du backend. Il ne le méritait pas : 177 lignes dans
deux fichiers, un seul consommateur, et un `.csproj` de plus pour une frontière que personne ne
risquait de franchir à l'envers. La symétrie entre les deux langages n'est pas un objectif en
soi — le backend a trois couches parce qu'il a un cas d'usage à isoler, le client n'en a pas.

**Pourquoi deux et pas un.** Trois réglages de `DeepBridge.Desktop.csproj` ne sont scopables
que par projet : `AllowUnsafeBlocks` (interop pointeurs du rendu GL), `NoWarn NU1701`
(EvilDICOM ne livre qu'un binaire .NET Framework) et `OutputType=WinExe`. Tout fusionner
étendrait ces trois relâchements au calcul pur, et ferait dépendre d'Avalonia les 25 tests qui
n'en ont pas besoin. Le nom ne portant plus le mot « Domain », c'est un commentaire en bas de
`DeepBridge.Dicom.csproj` qui porte désormais la consigne.

Coût réel : quatre projets dans la solution, aucune ligne de logique touchée.

### Trois autres points de la même revue

**Le cadrage cervical côté client** reste côté client, mais le raisonnement est maintenant
écrit dans `ARCHITECTURE.md` : la plage détectée est une proposition que l'utilisateur
corrige à la souris, donc un mauvais cadrage coûte deux clics et pas un redéploiement. Et
l'alternative se chiffre : déporter le cadrage veut dire envoyer 28 à 80 Mo par examen contre
20 Mo de plafond. Le jour où l'heuristique bougera souvent, ce sont les **seuils** qui
sortiront du binaire, pas le calcul.

**« Zéro duplication »** était une promesse trop large. Reformulée partout en *zéro
duplication de la logique décisionnelle* : les tags DICOM, le schéma OpenAPI et les modèles
Pydantic décrivent bien les mêmes données trois fois. Ce qui compte est que deux des trois
soient générés ou vérifiés depuis le contrat, jamais recopiés.

**RFC 7807** n'est pas adopté, et la raison est écrite plutôt que sous-entendue : le contrat
porte déjà un `code` énuméré, NSwag en fait un `enum ErrorCode`, et le ViewModel fait un
`switch` dessus — il n'analyse aucun message. Le standard n'apporterait ici qu'une rupture de
contrat pour un unique consommateur qui n'y gagne rien. À rouvrir le jour où un consommateur
externe apparaît.

### Au passage

Le paquet Poetry s'appelait encore `ai-api`. Renommé `deepbridge-backend` — sans coût depuis
que l'environnement vit dans `backend/.venv` : un venv in-project est indexé sur le chemin,
pas sur le nom.

---

## 2026-08-09 — `backend/` et `desktop/`, et une seule direction de dépendance

### Le problème

`services/`, `packages/`, `apps/` : trois racines pour deux exécutables, et rien dans les
noms ne disait où était le métier. À l'intérieur, `services/ai-api/api/` contenait
l'orchestration complète — décoder, segmenter, mesurer, recommander — dans le fichier de
routes. Le cas d'usage n'existait nulle part en tant que tel : il n'était testable qu'à
travers HTTP, et n'aurait pas survécu à un deuxième point d'entrée.

### Le découpage retenu

Deux racines, `backend/` et `desktop/`, chacune avec son `src/` et ses `tests/`. Le contrat
HTTP remonte à `contracts/`, parce qu'il n'appartient ni à l'un ni à l'autre. Rien
d'inventé : domaine / cas d'usage / adaptateurs, le découpage classique.

```
backend/src/{domain,application,infrastructure/{http,ml}}   + models/ tools/ training/ tests/
desktop/src/{DeepBridge.Dicom,DeepBridge.Desktop}          + tools/ tests/
contracts/  docs/  data/
```

Quatre dossiers versionnés à la racine, pas sept. `models/` (poids du U-Net) et le script de
mesure du dataset sont descendus dans `backend/`, qui est leur seul consommateur ; le harnais
de calibration du cou et ses annotations de référence dans `desktop/`, pour la même raison ;
`HISTORY.md` a rejoint `docs/`. Ce qui reste en haut est ce qui n'appartient à personne en
particulier : les deux exécutables, le contrat **entre** eux, et la doc qui parle des deux.

### Ce que le déplacement a fait apparaître

L'orchestration est sortie de `routes.py` vers `application/analyze_series.py`, derrière un
port `CarotidSegmenter`. Trois conséquences concrètes :

- le cas d'usage lève des erreurs **métier** (`NoDecodableImageError`,
  `NoMeasurableCarotidError`) ; c'est l'adaptateur HTTP qui décide qu'elles valent `400` ou
  `422`. Le métier ne connaît plus les codes de statut ;
- `routes.py` est passé de 110 lignes d'orchestration à une traduction ;
- les tests d'API qui substituaient `api.routes.extract_carotid_areas` substituent désormais
  l'adaptateur : ils ne passent plus par le module de routes pour atteindre les pixels.

**Un seul port a été créé**, parce qu'il a deux implémentations réelles (le U-Net, et un
double en test). Le chargement de `rules.yaml` n'en a qu'une : il reste un appel direct dans
la racine de composition, sans interface décorative.

### La règle est vérifiée, pas seulement écrite

`backend/tests/test_layers.py` lit les imports de `domain/` et `application/` et échoue si
l'un d'eux touche FastAPI, TensorFlow, OpenCV, Pydantic ou la configuration. Sans ce test, la
direction des dépendances tiendrait à la relecture — c'est-à-dire à rien, dans trois commits.

Côté C#, `Domain` et `Infrastructure` restent dans le même projet : la séparation tient à la
convention. La scinder en deux `.csproj` la ferait tenir par le compilateur ; ce sera justifié
le jour où quelqu'un l'aura enfreinte, pas avant.

### Vérifié

97 tests pytest, 58 tests C#, `ruff`, `mypy`, `dotnet format`, `dotnet build -warnaserror`,
et la régénération NSwag du client (aucun diff après changement du chemin de sortie).

---

## 2026-08-09 — Un écran vide dit maintenant pourquoi il est vide

### Le problème

Sélectionner un dossier au mauvais niveau donnait une liste vide, sans un mot. Sur le dataset
CHU Nice l'arborescence fait quatre niveaux (`scan/<étude>_CT/<étude>/<UID>/*.dcm`) et trois
d'entre eux produisent cette liste vide : l'erreur était la règle, pas l'exception. Le
2026-08-07, l'application a été crue cassée alors qu'elle fonctionnait.

### La correction

Le message dit ce qui a été trouvé et quoi faire, et il distingue les deux cas qui se
ressemblent à l'écran : « ce dossier est une série (40 coupes) : sélectionnez son dossier
parent » quand les `.dcm` sont dans le dossier choisi, « aucune série d'au moins 10 coupes
ici » sinon. Un libellé permanent au-dessus du sélecteur annonce le niveau attendu.

La cause racine n'était pas seulement le silence, c'était que **rien ne rattrapait ce que
`dicom-core` lève**. Un dossier illisible ou une série mélangée remontait jusqu'à un
gestionnaire d'événement `void` — c'est-à-dire jusqu'à la fermeture de l'application.
Les deux chemins (sélection d'une série, ouverture du visualiseur) attrapent désormais
`IOException` / `InvalidOperationException` et écrivent la raison dans le même bandeau, avec
un filtre `when` : les exceptions qu'on ne sait pas expliquer continuent de remonter plutôt
que d'être avalées.

`DicomSeriesReader.CountDicomFiles` reste dans `dicom-core` : le ViewModel décide du message,
il ne parcourt pas le disque.

---

## 2026-08-09 — Le contrat devient vérifiable, et il mentait déjà

### Le problème

`openapi.yaml` était déclaré source de vérité, mais rien ne le vérifiait : le client C#
généré n'était comparé à rien, et le schéma que FastAPI produit à partir des modèles
Pydantic n'était comparé à rien non plus. Trois artefacts libres de diverger en silence.

### Ce que la comparaison a trouvé

Écart réel, trouvé dès la première exécution : le service annonçait sur `422` le
`HTTPValidationError` par défaut de FastAPI, **que les gestionnaires d'erreurs ne renvoient
jamais** — ils renvoient un `ErrorResponse`, comme le contrat le décrit. La documentation
servie sur `/docs` était donc fausse sur le seul cas d'erreur qu'un client rencontre
vraiment. Les codes d'erreur du contrat sont maintenant déclarés sur la route ; le schéma
servi et le contrat disent la même chose.

Second écart, plus subtil : `warnings` portait un `default_factory`, que Pydantic ne fait pas
apparaître dans le schéma. Le contrat le promettait `required`, le schéma servi ne montrait
aucune garantie. Un défaut littéral (recopié par instance en Pydantic v2) rend la garantie
visible.

### Ce que le test compare, et ce qu'il ne compare pas

Comparer les deux documents en entier ne produirait que du bruit : descriptions, exemples,
`nullable` traduit autrement. Le test vise ce sur quoi un client se casse — chemins,
méthodes, codes de statut, noms de propriétés, et la sémantique de `required` **selon le
sens** :

- **en entrée**, `required` est une contrainte : les ensembles doivent être égaux, sinon le
  service accepte ce que le contrat refuse ;
- **en sortie**, `required` est une promesse : le champ doit être obligatoire *ou* porter un
  défaut côté Pydantic — dans les deux cas il est toujours sérialisé.

Côté client, un job CI régénère le `StenosisApiClient.Generated.cs` et échoue si le fichier
committé diffère. La version de NSwag y est figée : sans ça, l'en-tête du fichier généré
change tout seul et le garde-fou devient un faux positif.

---

## 2026-08-09 — Le visualiseur parle enfin à l'API

### Le problème

Les deux moitiés du produit existaient sans se parler : le client C# généré depuis le
contrat n'était appelé nulle part, et aucune mesure NASCET/ECST n'avait jamais atteint
l'écran. Le pipeline s'arrêtait à la détection du cou.

### Les quatre choix qui portent le câblage

**L'encodage PNG se fait avec Avalonia, pas dans `dicom-core`.** Le contrat attend des
coupes encodées ; `dicom-core` n'a pas le droit de dépendre d'un paquet UI et n'embarque
aucun codec. Avalonia sait déjà écrire du PNG et est déjà une dépendance de l'application :
`AvaloniaBitmapConverter.EncodePng` réutilise la conversion existante plutôt que d'ajouter
un encodeur. Les coupes partent telles qu'elles sont affichées — même fenêtrage.

**Le ViewModel d'analyse ne connaît ni HTTP ni Avalonia.** `StenosisAnalysisViewModel`
reçoit le client généré et l'encodeur (`Func<DicomMetadata, byte[]>`) par construction. Il
est donc testable sans serveur ni interface : sept tests couvrent le cas nominal, la
carotide non mesurable, la réindexation de la coupe lésée, `PixelSpacing` absent, le service
injoignable et une erreur du contrat.

**Une entrée absente n'est jamais inventée.** Le caractère symptomatique n'existe dans aucun
tag DICOM : c'est une case à cocher à **trois états**, l'indéterminé restant indéterminé —
la table de règles répondra « avis spécialisé requis » plutôt qu'une conduite fondée sur une
supposition. De même, `PixelSpacing` manquant **n'appelle pas** l'API : le service répondrait
422, l'écran le dit avant.

**Les index sont retraduits avant affichage.** `stenosis_slice_index` indexe les coupes
envoyées, pas la série : il est réinjecté dans la numérotation du curseur de coupes, la
seule visible à l'écran. Même logique pour les masques, superposés uniquement sur les coupes
réellement analysées.

### Vérifié

Bout en bout contre le service lancé en local, sur une vraie série TSA du dataset : `HTTP
200`, une carotide mesurée avec sa conduite à tenir (`rule_id`, `rules_version`), l'autre à
`null` avec le motif nommé dans `warnings`, huit masques PNG 256×256. Le cas 422
`STENOSIS_NOT_MEASURABLE` a été observé aussi — c'est ce qui s'affiche quand aucune carotide
n'est mesurable, jamais un 0 %.

`dotnet format`, `dotnet build -warnaserror`, 55 tests C# verts.

### Non vérifié

L'écran lui-même : rendu du panneau de résultats, alignement du masque sur la coupe,
comportement du bouton pendant une analyse longue. Cette validation manuelle est suivie à
part. Le plafond connu : une coupe pèse ~57 Ko encodée (mesuré), donc au-delà de ~350
coupes la requête dépasse la limite de 20 Mo du service et retourne `REQUEST_TOO_LARGE` —
l'écran affiche alors « réduisez la plage de coupes » plutôt qu'un sous-échantillonnage
silencieux qui fausserait la mesure.

---

## 2026-08-09 — Le dataset est apparié, et il écarte la recommandation chiffrée

### Le problème

La cible du brief pour O3 est une recommandation **chiffrée sur la cohorte** (« % de
complication pour ce profil »), pas une table de seuils. Elle suppose de relier une issue
opératoire à une étude DICOM. Personne ne savait comment une ligne du tableur se rattachait
à un dossier `scan/`, ni combien de cas survivraient à cet appariement. Tant que ce chiffre
n'existait pas, cette cible restait une intention.

### Ce qu'on a trouvé

La clé était déjà dans le tableur : la colonne `CODES` **contient le nom du dossier
d'étude**, sur 150 lignes. 149 tombent sur un dossier existant. Aucun autre appariement
n'était possible — les études sont pseudonymisées et ne portent aucun identifiant commun
avec le registre.

L'appariement est contrôlé sur deux axes indépendants du code : le sexe concorde avec le tag
DICOM sur 137/149 (ce qui établit au passage que `femme/homme` code `1 = homme`, l'inverse
de ce que l'intitulé suggère), et `StudyDate − DI` a une médiane de −17 jours avec 148/149
examens antérieurs à l'intervention. C'est bien un bilan pré-opératoire.

En retenant les études qui portent réellement une série carotidienne (`SeriesDescription`
commençant par `TSA`, ≥ 40 coupes) : **121 cas exploitables, 12 complications à J30**.

### La décision : on abandonne l'apprentissage, la table de règles reste la réponse O3

Quatre obstacles, et le premier suffit :

1. **Aucune colonne ne dit quel côté a été opéré.** La sortie visée est une probabilité par
   carotide, NASCET est calculé par côté, et l'issue opératoire n'est rattachable à aucune
   artère. Six commentaires libres mentionnent un côté, sur 651 lignes.
2. **Le registre ne contient que des opérés.** « Opérer ou ne pas opérer » n'a pas de
   contrefactuel dans une cohorte où personne ne s'est abstenu.
3. **12 événements** ne portent pas une régression sur âge, sexe, symptomatique et NASCET.
4. **Le NASCET n'est pas dans le tableur** : il viendrait de notre U-Net, dont la fiabilité
   n'a pas été mesurée. L'erreur de mesure s'ajouterait au bruit de l'issue.

Le tout est mesuré par `backend/tools/dataset-linkage.py` (rejouable, n'imprime que des agrégats) et
écrit dans `docs/DATASET.md`. Ce que le dataset autorise encore, si on veut un chiffre issu
de la cohorte, c'est un **taux de base descriptif** — jamais une prédiction individuelle.

### Le tableur n'est pas nettoyé, il est documenté

Registre tenu à la main : 7 lignes vides en fin de feuille, une sentinelle `x` mêlée aux
colonnes 0/1, des `#VALUE!` propagés dans `Durée KOP`, du texte libre dans une colonne codée,
et 87 cellules vides sur `Hématomes`. Rien de contradictoire en revanche — aucun doublon,
âges cohérents.

Aucun fichier nettoyé n'est produit : il vivrait dans `data/`, qui n'est jamais commité, donc
il ne serait partagé avec personne. Et le défaut qui compte — un vide vaut-il « non » ou
« non renseigné » ? — se tranche avec un médecin, pas avec un script. Les cinq règles de
normalisation à appliquer sont écrites dans `docs/DATASET.md`.

### Le déchet trouvé au passage

`AIT/AVC`, candidat évident au caractère symptomatique pré-opératoire, est en fait un
**événement post-opératoire** : ses 17 positifs sont tous positifs sur `cplction N`. L'entrée
`symptomatic` de la table de règles n'a donc pas de source confirmée dans le dataset ;
`S+` est le seul candidat plausible et demande une confirmation médicale. Trois autres points
d'ambiguïté sont listés en fin de `docs/DATASET.md`.

---

## 2026-08-08 — La recommandation sort d'une table de règles, pas du code (O3, MVP)

### Le problème

O2 rend un pourcentage NASCET. Un pourcentage n'est pas une conduite à tenir, et personne
dans l'équipe n'est habilité à décider laquelle. Le risque n'est pas de se tromper de
seuil — c'est d'enfouir des seuils cliniques dans des `if` imbriqués, où un médecin ne peut
ni les lire ni les corriger, et où un chiffre affiché n'est plus rattachable à sa source.

### La décision

Les seuils vivent dans `backend/src/domain/rules.yaml` : liste ordonnée, la première
règle dont toutes les conditions sont vraies gagne. `domain/recommendation.py` ne fait que
valider cette table et la parcourir — aucun seuil en dur dans le Python. Un référent médical
amende un fichier de données, pas du code.

Huit règles : `< 50 %`, `50–69 %` (symptomatique × sexe), `≥ 70 %` (symptomatique, et
asymptomatique modulé par l'âge). L'âge et le sexe, laissés ouverts par le cadrage, sont
intégrés là où la littérature les distingue vraiment : bénéfice non démontré chez la femme
entre 50 et 69 % (Rothwell, *Lancet* 2004;363:915-924), bénéfice non établi chez
l'asymptomatique au-delà de 75-80 ans (ACST-1, *Lancet* 2010;376:1074-1084).

### Les trois choix qui portent le résultat

**Une entrée inconnue ne devient jamais une valeur par défaut.** `symptomatic` absent ne
vaut pas « asymptomatique » : aucune règle qui contraint ce champ ne peut alors s'appliquer,
et la sortie est `no-rule-matched` / « avis spécialisé requis ». Supposer l'asymptomatique
par défaut aurait produit une conduite plausible et fausse sur une sténose serrée — l'erreur
la plus coûteuse de toute la chaîne.

**La recommandation est dérivée du seul NASCET, jamais d'ECST.** Les seuils de la table sont
des seuils NASCET ; ECST donne systématiquement une valeur plus élevée pour la même lésion,
l'y injecter surclasserait la conduite d'un cran. C'est écrit dans la docstring de
`recommend()` et dans le contrat, parce que rien dans les types n'empêche l'erreur.

**Une condition mal orthographiée fait échouer le démarrage, pas la décision.** `nascet_mn`
au lieu de `nascet_min` rendrait une règle silencieusement inatteignable. La table est donc
validée au chargement (champ inconnu, `rationale` manquant, version absente ⇒ le service ne
démarre pas). Chaque sortie porte `rule_id` et `rules_version` : une décision passée reste
rejouable après amendement de la table.

### Le contrat

Additif, aucune rupture : `/api/v2/*` inchangé, `recommendation_{left,right}` nullables,
`symptomatic` / `patient_age_years` / `patient_sex` optionnels. Version `2.1.0`. Client C#
régénéré depuis `openapi.yaml` (NSwag), pas édité à la main.

**Ce que ça n'est pas.** Cette table est un filet de sécurité, pas l'objectif du brief. La
recommandation dérivée des issues opératoires réelles du dataset CHU Nice reste à faire, et
dépend d'abord de l'appariement tableur ↔ études DICOM (fait le lendemain : voir l'entrée du
2026-08-09, qui l'écarte). Les seuils ci-dessus sont un **squelette de travail non validé
cliniquement**, et le fichier le dit en en-tête.

**Vérifié :** 82 tests pytest verts (dont une assertion par règle de `rules.yaml`, un
contrôle que toute règle ajoutée sans test fait échouer la suite, les bornes semi-ouvertes
49,99/50/69,99/70, les cas de rejet de la table, et le bout-en-bout HTTP). Ruff, `ruff
format` et mypy propres, `dotnet build` vert.

**Non vérifié :** aucune relecture par un référent médical — c'est la condition d'usage de
cette table. Aucune confrontation aux comptes rendus du dataset.

---

## 2026-08-07 — NASCET et ECST en millimètres, l'heuristique en pixels supprimée (O2)

### Le problème

Le pourcentage servi par l'API était `1 - sqrt(aire / aire_max)`, moyenné sur les coupes,
en **pixels**. Ni NASCET, ni ECST, aucun fondement clinique, et `PixelSpacing` jamais lu.
Le contrat V1 le nommait honnêtement (`pixel_area_ratio_v1`) en attendant — c'est cette
attente qui se termine ici.

### La mesure

Deux ratios standards, rapportés **côte à côte** par carotide (pour une même lésion, ECST
donne toujours une valeur plus élevée que NASCET — les afficher l'un sans l'autre est
trompeur) :

```
NASCET (%) = (1 - D_sténose / D_distale) × 100     (N Engl J Med 1991;325:445-453)
ECST   (%) = (1 - D_sténose / D_bulbe)   × 100     (Lancet 1998;351:1379-1387)
```

`domain/stenosis.py`, module pur : ni cv2, ni numpy, ni IO, mypy strict. Il reçoit les
aires de lumière par coupe (déjà produites par `inference/postprocess.py` — rien de
nouveau à extraire du masque) et le `PixelSpacing`, et rend les deux pourcentages.

### Les trois choix qui portent le résultat

**Le diamètre est le diamètre du cercle de même aire** (`d = 2·√(A/π)`), converti en mm
via les **deux** composantes de `PixelSpacing`. C'est un raccourci assumé et marqué
`ponytail:` dans le code : le diamètre luminal minimal réel (rectangle d'aire minimale,
transformée de distance) est plus fidèle sur une lumière très excentrée. Il se substitue
sans toucher au reste, la conversion en mm restant la même.

**Le côté du bulbe n'est pas déduit de l'orientation des coupes.** Supposer « le bulbe est
en bas de la pile » aurait été une hypothèse silencieuse sur l'ordre d'envoi côté C#, cassée
au premier dossier acquis dans l'autre sens. Le bulbe carotidien est la partie la plus large
du vaisseau : le segment dont le calibre **médian** est le plus grand est le côté bulbaire,
l'autre est la carotide interne distale. Effet de bord utile : `ECST ≥ NASCET` devient une
propriété garantie par construction, testée comme telle.

**Médiane pour le calibre distal, maximum pour le bulbe.** La médiane encaisse une coupe
mal segmentée sur le segment de référence ; le maximum est ce que veut dire « bulbe ».
Premier essai avec le maximum des deux côtés : un seul faux positif de segmentation sur le
segment distal suffisait à inverser bulbe et distale. La médiane a corrigé ça.

### Ce qui échoue plutôt que de rendre 0 %

`PixelSpacing` absent ou non positif ⇒ `422`, jamais de repli sur les pixels — une longueur
sans échelle n'est pas une mesure. Rien de segmenté, ou lumière minimale en bord de série
(donc pas de calibre de référence des deux côtés de la lésion) ⇒ la carotide est `null`
avec son code dans `warnings` ; les deux ⇒ `422 STENOSIS_NOT_MEASURABLE`. Chaque mesure
porte son `confidence` (part des coupes exploitées, amortie par la profondeur des segments
de référence) et son `slices_measured`.

**Conséquence non évidente : une coupe unique ne peut plus produire de pourcentage.** C'est
correct — NASCET sans calibre de référence n'existe pas — mais ça supprime le test « une
image, un résultat » qui existait, et ça impose au client d'envoyer une plage cervicale
assez large.

### Le contrat

`/api/v1/*` est **remplacé**, pas doublé : `/api/v2/*`, et `stenosis_heuristic.py` supprimé.
Garder la V1 en parallèle aurait été maintenir un pourcentage sans fondement clinique
pendant que le vrai calcul existe à côté. Aucun client n'était câblé dessus, donc aucun
consommateur ne casse. `pixel_spacing_mm` devient obligatoire en entrée. Client C#
régénéré depuis `openapi.yaml` (NSwag), pas édité à la main.

**Vérifié :** 57 tests pytest verts (dont 20 sur `domain/stenosis.py` : cas connu à 50 %
NASCET / 68,75 % ECST, invariant ECST ≥ NASCET, `PixelSpacing` manquant, masque vide,
série vide, lésion en bord de série, coupes non segmentées, outlier sur le segment distal),
ruff et mypy propres, `dotnet build -warnaserror` et `dotnet format` verts.

**Non vérifié :** aucune confrontation aux comptes rendus du dataset CHU Nice. Les
pourcentages sortent d'un masque U-Net dont la fiabilité est elle-même en question — la
mesure est juste, sa matière première n'est pas validée.

---

## 2026-08-07 — Détection du cou : seuils sortis du code, puis calibrés sur le dataset (O1)

### Le problème

Trois nombres magiques pilotaient `NeckDetectionService`, sans nom ni justification :
`0.35` (fraction de la série explorée de part et d'autre de la coupe médiane), `0.9`
(seuil de sortie de plage, en fraction du pic de ratio d'air) et `10` (niveau de gris
sous lequel un pixel compte comme vide). Interdit par les standards de code du dépôt
(« toute constante clinique est nommée et documentée »), et surtout : **impossible de
calibrer ce qu'on ne peut pas faire varier sans recompiler.**

### Étape 1 — rendre la calibration possible

`NeckDetectionSettings` (record, `Models/`) porte les seuils, nommés et commentés.
`DetectNeckAsync` prend un paramètre optionnel. Deux gardes ajoutées, puisque les seuils
deviennent pilotables de l'extérieur : série vide ⇒ `ArgumentException` (au lieu d'un
`KeyNotFoundException` opaque 30 lignes plus loin), fraction négative ramenée à 0.

`SelectNeckRange` et `SearchWindow` ont été extraits de `DetectNeckAsync`. Motif précis :
**l'outil de calibration devait rejouer le vrai code de décision, pas une copie.** Une
réimplémentation de l'algorithme dans le banc d'essai aurait mesuré la copie.

### Étape 2 — le banc d'essai (`desktop/tools/neck-validation.cs`)

Tester 2 520 combinaisons de seuils en relisant 65 Go de DICOM à chaque fois est
irréaliste. Le mode `profile` ne lit donc les pixels **qu'une seule fois** et met en cache,
par coupe, un **histogramme des 256 niveaux de gris** : n'importe quel seuil d'air se
recalcule ensuite par simple somme préfixe, sans retoucher au DICOM. Le balayage complet
passe de plusieurs heures à quelques secondes.

Le même passage produit une **reconstruction coronale** (projection d'intensité maximale)
graduée toutes les 50 coupes, qui sert de support d'annotation.

Application « file-based » .NET 10, hors solution et hors CI : elle dépend d'un dataset qui
n'est pas dans le dépôt, un test qui ne peut pas s'exécuter en intégration continue n'a
rien à y faire.

### Étape 3 — la vérité terrain

42 séries TSA tirées au sort (graine fixe, reproductible), annotées à l'**angle mandibulaire**
— repère du niveau C3-C4, là où la carotide primitive se divise. Puis **24 séries
disjointes** annotées à part, avant tout calcul, comme jeu de test.

Contrôle de cohérence : rapportée à la longueur de série, la bifurcation tombe entre 0,38 et
0,59 (médiane 0,48) sur les 66 séries — cadrages homogènes, aucune aberration.

Les annotations sont versionnées (`tools/neck-annotations-*.csv`), indexées par empreinte
SHA-256 du nom de dossier : la calibration reste reproductible sans qu'un identifiant lié à
un patient entre dans le dépôt.

### Ce que la mesure a montré

**Les seuils d'origine échouaient largement.** La plage détectée contenait la bifurcation
dans 69 % des cas (29/42) — pour un critère fixé à 95 %.

Le balayage a d'abord donné 90,5 % au mieux (38/42), **sans aucune combinaison atteignant
95 %**. Le détail par série a expliqué pourquoi : les 4 échecs étaient des ratés serrés
(19 à 45 coupes, soit 12 à 28 mm) et 3 sur 4 dans le même sens — la plage s'arrête juste
en dessous de la bifurcation. Plusieurs cas réussis passaient avec une marge de 0 coupe.

*Le diagnostic ne vient pas du pourcentage agrégé, mais du détail par série. Un taux global
n'aurait dit que « ça rate », pas « ça rate toujours du même côté, et de peu ».*

D'où l'ajout d'un quatrième paramètre, `MarginSlices` : une marge de sécurité de part et
d'autre de la plage détectée, bornée à la fenêtre explorée. Rogner trop coûte infiniment
plus cher qu'envoyer quelques centaines de coupes en trop.

| Seuils | Calibration (42) | Test disjoint (24) | Coupes gardées |
|---|---|---|---|
| Origine `0.35 / 0.9 / 10`, sans marge | 29/42 = **69,0 %** | 20/24 = **83,3 %** | ~22 % |
| Retenu `0.25 / 0.90 / 40`, marge 60 | 42/42 = **100 %** | 24/24 = **100 %** | ~36 % |

Sensibilité de la marge sur le jeu de test : 0 ⇒ 87,5 %, 20 ⇒ 95,8 %, 40 ⇒ 100 %,
60 ⇒ 100 %. La marge 60 est retenue pour garder une réserve au-delà du premier point qui
atteint 100 %.

Le coût est réel et assumé : on envoie 36 % de la série au lieu de 22 %. C'est toujours une
réduction d'un facteur 3, et le contrat du module est de ne pas perdre la bifurcation.

### Vérifié

`dotnet test DeepBridge.slnx` : 38 tests verts (33 avant). Cinq cas ajoutés, dont un
**canari sur les valeurs par défaut** : ces nombres sont une mesure, pas une préférence —
si quelqu'un les change, le test tombe et renvoie ici.

Résultats reproduits depuis les fichiers d'annotation versionnés du dépôt (42/42 et 24/24),
et non seulement depuis les fichiers de travail.

### Les limites, à dire telles quelles dans le rapport

**L'annotation n'est pas clinique.** Le repère de l'angle mandibulaire est un proxy
anatomique posé par un non-radiologue sur une reconstruction, pas un pointage de la
bifurcation par un praticien. Précision estimée : ±2 à 3 cm. Le test de contenance tolère
cette imprécision — les marges des cas réussis se comptent en dizaines de coupes — mais
**la validation par Gregory Galli reste nécessaire** avant tout usage clinique.

**66 séries ne prouvent pas 95 %.** Le taux observé est de 100 %, mais la borne basse de
l'intervalle de confiance à 95 % pour 66/66 est de 94,5 %. Le critère est atteint en
estimation ponctuelle, pas démontré au sens statistique fort.

**La marge est en coupes, pas en millimètres.** Toutes les séries du dataset font 0,625 mm
d'épaisseur ; sur un protocole plus épais, 60 coupes couvriraient une distance physique
différente. Marqué `ponytail:` dans le code, à convertir via `SliceThickness` dès qu'un
second protocole apparaît.

**Une seule série par patient.** Seules les acquisitions décrites `TSA` (troncs
supra-aortiques) sont retenues ; le comportement sur d'autres protocoles cervicaux n'est
pas mesuré.

---

## 2026-08-07 — `DicomMetadata` : PixelSpacing complet, âge et date de naissance

### Le problème

`PixelSpacing` (0028,0030) porte **deux** décimales — espacement entre lignes et entre
colonnes. Le mapper n'en gardait que la première (`Split('\\')[0]`) : correct tant que les
pixels sont carrés, faux dès qu'ils ne le sont pas, et invérifiable puisque l'information
était perdue au parsing. `PatientAge` (0010,1010) et `PatientBirthDate` (0010,0030)
n'étaient pas lus du tout. O2 (pixels → mm) et O3 (l'âge module la recommandation) en
dépendent.

### Décision

**Absent ⇒ `null`, jamais une valeur inventée.** `PixelSpacingRow` / `PixelSpacingColumn`
et `PatientAgeYears` sont nullables. Une paire incomplète ou non positive est traitée comme
absente : mieux vaut pas de spacing du tout qu'un demi-spacing qu'un appelant croira
complet. Cohérent avec la règle du contrat HTTP (« un calcul impossible produit une erreur
explicite, jamais `0.0` en silence »).

**L'âge vient du tag s'il existe, sinon du calcul.** `PatientAge` est souvent vide dans les
exports anonymisés ; on retombe sur `PatientBirthDate` + `StudyDate` (d'où l'ajout de
`StudyDate`). Si aucune des deux informations n'est là, `null`.

**Le seul consommateur actuel, `VolumePointCloudBuilder`, garde un repli à 1 mm** — sa
sortie est normalisée, la géométrie relative suffit pour un aperçu. Le repli est marqué
`ponytail:` dans le code : il ne doit pas être recopié dans le calcul O2, qui devra refuser
`null`.

### Vérifié

`DicomMetadataMapperTests` (9 cas) construit des `DICOMObject` en mémoire : tags présents,
tags absents, paire `PixelSpacing` incomplète, `AgeString` en années/mois/jours, âge dérivé
avec anniversaire non atteint. `dotnet test DeepBridge.slnx` : 42 tests verts, aucune
régression sur les champs déjà lus.

**Non vérifié :** aucun fichier DICOM réel du CHU n'a été relu avec ce mapper (pas de
dataset sur la machine de dev). Le format des tags est couvert par des objets synthétiques,
pas par les exports du scanner.

---

## 2026-08-07 — .NET 8 → .NET 10 et mise à jour des dépendances

### Pourquoi c'était obsolète

**.NET 8 sort de support le 10 novembre 2026.** Au-delà, plus aucun correctif de sécurité.

**`pyproject.toml` n'avait pas bougé depuis la Phase 1.** Le plafond `python <3.13` venait
de TensorFlow 2.16, qui ne supportait pas encore 3.13 ; TF 2.21 le supporte, la contrainte
n'avait plus de raison d'être. `numpy` était bloqué en 1.x alors que l'écosystème est passé
en 2.x.

### Pourquoi on a changé

**Aucun besoin fonctionnel.** Le projet n'utilise aucune API .NET 9 ou 10 : la migration
n'apporte ni fonctionnalité ni performance. Le seul enjeu est de ne pas tourner sur un
runtime qui ne reçoit plus de correctifs.

À formuler tel quel dans le rapport : migrer « parce que c'est plus récent » n'est pas un
argument d'ingénieur ; migrer pour rester sur une version supportée en est un.

### Comment

| | Avant | Après |
|---|---|---|
| **.NET** (4 `.csproj`) | net8.0 | **net10.0** (LTS jusqu'à nov. 2028) |
| Avalonia (×6 paquets) | 11.3.8 | 11.3.13 |
| Microsoft.NET.Test.Sdk | 17.14 | 18.8 |
| coverlet.collector | 6.0 | 10.0 |
| **python** | `>=3.10,<3.13` | **`>=3.12,<3.14`** |
| tensorflow | 2.16 | **2.21** |
| numpy | 1.26 | **2.5** |
| opencv-python | 4.11 | 5.0 |
| pillow | 10 | 12.3 |
| fastapi / uvicorn | 0.115 / 0.32 | 0.141 / 0.52 |
| pydantic | 2.6 | 2.13 |
| ruff / mypy | 0.12 / 1.13 | 0.16 / 2.3 |
| pytest | 8.3 | 9.1 |

**Écarté volontairement :** Avalonia 12 (ruptures d'API pour zéro besoin) et xunit v3
(migration de code des tests, non justifiée).

**Plancher Python relevé de 3.10 à 3.12.** `matplotlib` 3.11 exige ≥ 3.11, ce qui a forcé
l'arbitrage. Mais le plancher `>=3.10` était de toute façon **une déclaration sans preuve** :
la CI ne testait que 3.12, personne n'avait jamais lancé le projet sur 3.10. La CI est
passée en matrice `[3.12, 3.13]` pour que la plage déclarée soit la plage testée.

### Ce que la migration a révélé

Trois problèmes qui n'étaient pas visibles avant de compiler. C'est la partie intéressante
pour le rapport.

**1. Une version qui n'existe pas.** Premier essai : aligner les 6 paquets Avalonia sur
11.3.19. Or `Avalonia.Controls.DataGrid` s'arrête à 11.3.13 — la version suivante est
12.0.0. NuGet a donc résolu DataGrid en 12.0.0, qui exige Avalonia ≥ 12, d'où une erreur
`NU1605` (*package downgrade*).
→ *Dans une famille de paquets, la version cible est l'intersection des versions
disponibles, pas le maximum de l'un d'eux.*

**2. Une faille de sécurité préexistante, jusque-là invisible.** `Avalonia.Desktop` tire
`Tmds.DBus.Protocol` 0.21.2, affecté par
[GHSA-xrw6-gwf8-vvr9](https://github.com/advisories/GHSA-xrw6-gwf8-vvr9) (high :
usurpation de signaux D-Bus, déni de service). L'audit NuGet du SDK 10 la remonte, et
`TreatWarningsAsErrors` en fait une **erreur de build** : la CI aurait cassé au premier PR.
Corrigé en 0.21.3.
→ *La migration n'a pas créé la faille, elle l'a rendue visible. Argument en faveur d'un
outillage strict.*

**3. La CI mentait sur les fins de ligne.** `dotnet format` échouait en local sur tous les
`.cs` et passait en CI. Cause : `.editorconfig` impose CRLF, mais rien ne garantissait la
conversion — les runners Windows GitHub utilisent `core.autocrlf=true`, les postes de dev
`input`. Le résultat dépendait donc de la config Git de chacun.
Corrigé par `*.cs text eol=crlf` dans `.gitattributes` : l'attribut `eol` prime sur
`core.autocrlf`, contrairement à `text=auto` qui n'aurait rien changé sur un poste en
`input`.
→ *Une CI verte ne prouve rien si elle teste une configuration que personne n'utilise.*

### Le risque réel, et comment il a été levé

Le seul vrai danger était `models/carotide_detector_v2.h5` : un modèle Keras au format H5
hérité, alors que TensorFlow 2.16+ tourne sur Keras 3, dont les règles de chargement des
`.h5` ont changé.

Ce risque a d'abord bloqué la mise à jour, non parce qu'il était élevé, mais parce
qu'**aucun environnement Python n'était installé sur le poste** : il n'était pas mesurable.
Une fois Python 3.12 et Poetry en place, `pytest` charge le vrai modèle et le risque devient
vérifiable en une commande.

*Point de méthode : ce n'était pas le risque qui interdisait la mise à jour, c'était
l'impossibilité de le mesurer.*

Le chargement a été contrôlé **explicitement**, et non déduit du vert des tests :
`StenosisModel._load` capture toute exception et renvoie `None`, donc un modèle illisible
produirait un service qui démarre quand même. `is_loaded` et le nombre de paramètres ont
été affichés directement.

### Vérifié

| Contrôle | Résultat |
|---|---|
| `dotnet build -warnaserror` | 0 warning, 0 erreur |
| `dotnet test` | 33/33 |
| `dotnet format --verify-no-changes` | OK |
| Chargement du `.h5` (1 946 305 paramètres) + prédiction | OK sur Python **3.12 et 3.13** |
| `pytest` | 31/31, 91 % de couverture |
| `ruff` / `mypy` | verts |
| `pre-commit run --all-files` | 9/9 hooks |

**Non vérifié :** le rendu OpenGL et les dialogues Avalonia (aucun environnement graphique
disponible), et la matrice CI, qui ne s'exécute que sur GitHub Actions.

### À corriger un jour

`StenosisModel._load` fait `except Exception: return None`. Un modèle illisible donne donc
un service qui démarre et répond 500 sur chaque requête. Pour un outil d'aide au diagnostic,
échouer au démarrage serait plus sûr que dégrader en silence. Hors périmètre ici, à traiter
avec O2.

---

## 2026-08-04 — Les Views court-circuitaient les ViewModels

**Le problème.** Le découpage en dossiers avait l'air propre, mais les Views Avalonia
(`.axaml.cs`) appelaient directement les services métier de `desktop/src/DeepBridge.Dicom`, sautant
la couche ViewModel. Plus un ViewModel mort et dupliqué, un `Model` qui faisait de l'I/O,
et ~250 lignes de `INotifyPropertyChanged` écrites à la main.

L'architecture était respectée dans l'arborescence, pas dans le flux d'appels — un défaut
qu'une revue de dossiers ne voit pas.

**Corrigé.** Adoption de CommunityToolkit.Mvvm ; chaque fenêtre a un ViewModel qui possède
l'état et appelle les services, le code-behind ne fait plus que relayer les événements UI.
Le parsing DICOM sort de `DicomMetadata` (qui redevient une DTO) vers
`Reading/DicomMetadataMapper.cs`.

**Trois bugs trouvés en passant :**
1. `ReadAllDicomFiles` **excluait la première coupe de chaque série** (`Skip(1)` après
   l'avoir lue pour valider le numéro de série) — N fichiers donnaient N-1 coupes.
2. Le bouton Annuler de la détection du cou n'annulait rien : `CancellationToken` créé mais
   jamais transmis au service.
3. « Patient Sexe » affichait `PatientName`, par copier-coller.

**Vérifié :** build, format et 33 tests verts.

---

## 2026-08-03 — Phase 4 : le contrat avant le code

**Le problème.** Un service Flask et un client C# écrit à la main : deux représentations du
même contrat HTTP, désynchronisables en silence.

**Décision.** `contracts/openapi.yaml` devient la source de vérité, le client C#
est **généré** par NSwag. Un changement d'API qui casse le client casse maintenant la
compilation, pas la démo.

**L'arbitrage important — le calcul de sténose reste une heuristique en pixels.** Une
version antérieure du contrat annonçait `nascet_percent`/`ecst_percent`. Ce calcul dépend de
O2, non implémenté. Publier `nascet_percent` pour un chiffre qui n'en est pas un serait
malhonnête, et dangereux dans un contexte médical. Le contrat V1 expose donc l'heuristique
sous son vrai nom : `stenosis_{left,right}_heuristic_percent`, `method: "pixel_area_ratio_v1"`.
Le jour où O2 est fait, ce sera une rupture de compatibilité versionnée, pas un renommage
silencieux.

**Aussi :** `/api/process-single` abandonné plutôt que migré (aucun consommateur).
`config.ini` → `settings.py` (variables d'environnement, plus de chemin relatif). Le modèle
`.h5` passe sous Git LFS. Le `Dockerfile` produit à cette étape n'a **jamais été buildé**
faute de démon Docker — supprimé le 2026-08-04 : du code livré non exécuté est une dette,
pas un livrable.

---

## 2026-08-03 — La vue 3D avait disparu

**Le problème.** La Phase 3 annonçait « Fait », mais la suppression des projets WinForms
avait emporté `Dicom3D.cs` (542 lignes, nuage de points + OpenGL) sans le migrer.

Nuance qui compte pour le rapport : **ce n'est pas une régression du produit**. Ce fichier
n'était utilisé que par un formulaire WinForms ; l'app Avalonia n'avait jamais exposé la 3D.
C'est un écart entre le plan et l'exécution.

**Décision :** reconstruire, en séparant ce que l'original mélangeait.
- `VolumePointCloudBuilder` (dicom-core) — reconstruction volumique **pure**, sans GL.
- `Volume3DControl` (desktop/src/DeepBridge.Desktop) — rendu sur `Avalonia.OpenGL`, déjà inclus dans le
  paquet Avalonia, au lieu d'`OpenTK.GLControl` qui est WinForms-only.

Le point structurant : **le volume est calculable et testable sans GPU ni fenêtre.** C'est
ce qui rend les tests xUnit possibles.

**Laissé de côté** par rapport à l'original (1259 lignes) : coupe oblique, sliders de plan
de coupe, sauvegarde sur disque. À rouvrir seulement si un besoin réel apparaît.

**Reste à valider manuellement :** le rendu GL réel (rotation/zoom sur un vrai dossier
DICOM) n'a jamais pu être testé, faute d'environnement graphique.

---

## 2026-07-30 — Réduire le périmètre plutôt que bâcler

**Le problème.** 8 phases planifiées, un mois, 3 personnes, et un rapport à écrire en
parallèle. Tenir le plan complet supposait de livrer sans vérifier.

**Décision.** Périmètre réduit aux phases 0 à 4 (assainissement, sécurité de l'API,
outillage/CI, monorepo, contrat OpenAPI). Les objectifs cliniques O1/O2/O3 sortent du
document et passent en issues GitHub.

Ce n'est **pas une régression** : aucune version validée de O1/O2/O3 n'a jamais existé. On
ne perd rien, on cesse de prétendre qu'ils étaient en cours.

Un tag `legacy-pre-refactor` a été posé avant toute suppression de code.

---

## Phases 0 à 2 — L'état de départ

Ce qui justifiait la refonte, mesuré avant de commencer :

- **Duplication.** Cinq fichiers identiques à la ligne près entre les deux projets C#.
  `DicomViewerForm.cs` avait divergé de 365 lignes — fork silencieux, personne ne savait
  laquelle des deux versions faisait foi. Le modèle de 23 Mo était présent deux fois.
- **Structure.** Deux fichiers de plus de 1250 lignes mélangeant UI, parsing DICOM, rendu
  OpenGL et appels HTTP. Un dossier `Misc/` contenant `DicomProcessor.cs` **et**
  `DicomProcessor2.cs`.
- **Git.** 91 fichiers `bin/`, `obj/`, `.vs/` versionnés, des `.bak` committés (versioning
  manuel par copie de fichier, dans un dépôt Git), `.gitignore` de 7 lignes. `.git` pesait
  43 Mo.
- **Sécurité, côté API Flask.** `debug=True` avec `host='0.0.0.0'` (console Werkzeug
  exposée → RCE), un chemin de dossier fourni par le client et lu sur le serveur (path
  traversal), `CORS(app)` sans origine, les exceptions renvoyées telles quelles au client,
  aucune limite de taille d'upload. **Les cinq failles ont été fermées en Phase 1.**
- **Dépendances.** Un `requirements.txt` de 4 lignes non pinnées qui ne permettait même pas
  de démarrer l'API, et un second fichier ailleurs — deux sources de vérité.
- **Rien d'automatisé.** Aucun test, aucune CI, aucun linter, aucun formateur.

**Livré :** dépôt assaini, failles fermées, dépendances unifiées sous Poetry, et
l'outillage qui manquait (Ruff, mypy, pytest, xUnit, `.editorconfig`, pre-commit, gitleaks,
GitHub Actions).

---

## Décisions structurantes

**D1 — Le crop du cou se fait en C#, jamais en Python.** Le client détient déjà la série en
mémoire ; transférer 500 coupes pour en garder 60 est absurde. L'API ne reçoit que des
coupes déjà cadrées. *Conséquence :* l'endpoint qui prenait un chemin de dossier a été
supprimé plutôt que corrigé.

**D2 — NASCET/ECST et la recommandation vivront en Python.** C'est là que sont les masques
et les contours. Une seule implémentation, testée en pytest, sans build .NET dans la boucle.

**D3 — Le client C# est généré depuis `openapi.yaml`.** Pas de client HTTP écrit à la main.

**D4 — ShadUI est le design system, on n'en écrit pas un.** Le client avait ses propres
jetons de couleur, ses rôles typographiques et un `SectionCard` maison ; tout cela existait
déjà dans la bibliothèque, en mieux tenu. Les vues consomment les composants et les classes
de ShadUI directement. *Conséquence :* la migration vers Avalonia 12, exigée par ShadUI ≥
0.2.0. Seul reste local ce que ShadUI ne peut pas connaître — les couleurs de l'entourage
d'une coupe en niveaux de gris, qui doivent rester neutres dans les deux variantes de thème
sous peine de biaiser la lecture des gris.

**D5 — Une seule fenêtre, la navigation se fait par échange de view model.** `MainWindow`
expose un `ContentControl` lié à `ShellViewModel.CurrentPage` ; `App.axaml` associe chaque
view model à sa vue par `DataTemplate`, résolu à la compilation. *Conséquence :* les vues
n'ont plus de code-arrière — tout ce qui était piloté à la main (image de la coupe, masque,
libellés, géométrie du repère de position) est devenu une propriété liée.
