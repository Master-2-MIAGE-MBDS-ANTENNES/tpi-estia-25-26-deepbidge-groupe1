# Dataset CHU Nice 2020/2021 — ce qu'il contient et ce qu'on peut en tirer

> Le dataset n'est **pas** commité (`data/` est ignoré) et ne doit pas l'être. Ce document
> décrit des **colonnes et des effectifs**, jamais des lignes : aucune donnée patient, même
> anonymisée, ne doit apparaître ici, dans les tests ou dans les logs.

Tous les chiffres ci-dessous sont produits par `tools/dataset-linkage.py`, rejouable sur la
copie locale du dataset. Mesures du 2026-08-09 (issue #9).

## Contenu

```
data/dataset_chu_nice_2020_2021/
├── BaseCarotideAnonymisée.xlsx   # 1 feuille « TOUT », 658 lignes (651 utiles), 24 colonnes
└── scan/                          # 150 études, 138 008 fichiers .dcm (+ les .cab d'origine)
    └── <AEtitle>_<IP>_<horodatage>_CT/<même nom sans suffixe>/<SeriesUID>/*.dcm
```

Le tableur est un **registre opératoire** : une ligne = une endartériectomie carotidienne
réalisée. Interventions de 2011 à 2017 (`DI`), naissances de 1917 à 1978 (`DDN`).
L'horodatage des dossiers `scan/` est celui de l'export (janvier 2021), pas celui de l'examen.

## La jointure : la colonne `CODES`

La question ouverte de #9 (« comment rattacher une ligne à une étude ? ») a une réponse
directe : la dernière colonne du tableur, `CODES`, **contient le nom du dossier d'étude**.
Elle est renseignée sur exactement 150 lignes.

| Mesure | Valeur |
|---|---|
| Lignes portant un code | 150 / 651 |
| Codes appariés à un dossier existant | **149** |
| Code sans dossier | `..._20210118175751598_SR_CT` |
| Dossier sans code | `..._20210125173026269_CT` |

Rien ne permet d'affirmer que ces deux orphelins sont la même étude ré-exportée : les
horodatages diffèrent d'une semaine. Ils restent non appariés.

Aucune autre jointure n'est possible : les études sont pseudonymisées (`PatientID` numérique,
`PatientName` = `CT_<PatientID>`, `PatientBirthDate` vide), et le tableur ne porte pas de
`PatientID`. Sans la colonne `CODES`, l'appariement serait mort.

### Contrôles qui valident l'appariement

Deux vérifications croisées entre le tableur et les tags DICOM des 149 études appariées :

- **Sexe** : concordant sur **137/149 (92 %)**. La colonne `femme/homme` code donc
  `1 = homme`, `0 = femme` — l'inverse de ce que l'intitulé laisse lire. Les 12 discordances
  sont soit des erreurs de saisie, soit des lignes mal codées ; elles ne sont pas explicables
  depuis le dépôt.
- **Chronologie** : `StudyDate − DI` a une médiane de **−17 jours**, **148/149** examens
  précèdent l'intervention et **140** tombent dans l'année qui la précède. C'est le
  comportement attendu d'un bilan pré-opératoire — la jointure tient.

147 `PatientID` distincts pour 149 études : deux patients ont deux examens.

## Sémantique des colonnes

Ce qui est **établi par les données** :

| Colonne | Ce qu'on a vérifié |
|---|---|
| `Ordre tout` | Identifiant de ligne, 1..651, unique. Seule clé technique fiable. |
| `Numéro` | **N'est pas un identifiant patient** : 365 valeurs pour 651 lignes, et deux lignes partageant un `Numéro` n'ont jamais la même `DDN`. Probablement un rang de série. |
| `femme/homme` | `1 = homme` (463), `0 = femme` (188) — établi par les tags DICOM. |
| `AIT/AVC` | 17 positifs, **tous** également positifs sur `cplction N`. C'est un **événement neurologique post-opératoire**, pas le caractère symptomatique pré-opératoire. |
| `S+` | 250/651 positifs, sans lien avec `AIT/AVC` (9/250 contre 8/401) : ce n'est pas une colonne de complication. **Seul candidat plausible au caractère symptomatique pré-opératoire** — non confirmé. |
| `cplication J30` | Composite « une complication dans les 30 jours » : 87 positifs, qui recouvrent presque toutes les colonnes `cplction N`, `cplction C` et `Hématomes`. Deux lignes `cplction N = 1` restent à `J30 = 0` (saisie). |
| `cplction N (stroke + periph)` / `cplction C ` | Complications neurologiques (33) et cardiaques (22). |
| `Hématomes` | 20 positifs, mais **94 cellules vides** — vide ≠ 0, la colonne semble remplie tardivement. |
| `re inter` / `Anomalie` | Reprise chirurgicale (17) et anomalie per-opératoire (18) ; `Anomalie comm` en donne le texte libre. |
| `x` | Valeur sentinelle « inconnu » présente sur une ligne, dans plusieurs colonnes. |

Ce qui **n'existe pas** dans le tableur, et qui compte :

- **Aucune colonne de côté opéré** (droite / gauche). Six commentaires libres le mentionnent,
  sur 651 lignes.
- **Aucun degré de sténose**. Pas de NASCET, pas d'ECST, pas de mesure de diamètre.
- Aucune ligne de patient **non opéré** : le registre ne contient que des opérés.

## Effectifs exploitables

Toutes les études appariées ne portent pas les carotides. En appliquant la convention du
README (série dont le `SeriesDescription` commence par `TSA`, au moins 40 coupes) :
**121 des 149 études appariées sont exploitables**. Les 28 autres ne contiennent qu'un
crâne, des reformats ou un tout autre territoire (aorte abdominale, membre inférieur).

Le `StudyDescription` n'est pas un critère fiable ici : 34 études s'annoncent
« ANGIOSCANNER CEREBRAL » alors qu'elles portent bien une série TSA. C'est la description de
série qui tranche, pas celle de l'étude.

| Issue | Positifs / 149 appariées | Positifs / 121 exploitables |
|---|---|---|
| `cplication J30` | **12** (+1 `x`) | **12** (+1 `x`) |
| `cplction N` | 7 | 7 |
| `cplction C ` | 2 | 2 |
| `Hématomes` | 4 (26 vides) | 4 |
| `re inter` | 3 | 3 |

Les 12 complications à J30 tombent toutes dans le sous-ensemble exploitable — l'effectif
utile pour un apprentissage est donc **121 cas pour 12 événements**.

## Conclusion pour #10

**#10 n'est pas réalisable tel que spécifié, et pas à cause de l'effectif seul.** Quatre
obstacles, du plus rédhibitoire au moins :

1. **L'issue n'est pas rattachable à une artère.** La sortie de #10 est une probabilité par
   carotide (NASCET est calculé par côté), mais aucune colonne ne dit quel côté a été opéré.
   Une complication ne peut pas être attribuée à l'artère mesurée.
2. **Il n'y a pas de contrefactuel.** Le brief demande « opérer ou ne pas opérer » ; toutes
   les lignes du registre sont des patients opérés. On ne peut pas apprendre le bénéfice
   d'une abstention sur une cohorte où personne ne s'est abstenu.
3. **12 événements pour 121 cas exploitables.** Même en ignorant 1 et 2, une régression
   logistique sur âge, sexe, caractère symptomatique et NASCET demande un ordre de grandeur
   d'événements de plus. Tout pourcentage sorti de 12 événements serait un chiffre sans
   intervalle utilisable — et la contrainte « un effectif insuffisant se dit » de #10
   s'appliquerait alors à *tous* les profils.
4. **Le prédicteur central est absent du tableur.** Le NASCET devrait venir de notre propre
   U-Net, dont la fiabilité n'est pas mesurée (#11) : l'erreur de mesure s'ajouterait au
   bruit de l'issue.

**Ce qui reste livré pour O3 : la table de règles de #4** (`services/ai-api/domain/rules.yaml`),
qui répond sans données d'issue et reste amendable par un référent médical.

**Ce que le dataset autorise encore**, si on veut un chiffre issu de la cohorte : un **taux
de base descriptif** (complication à J30 : 87/651 sur le registre complet, 12/149 sur le
sous-ensemble imagé), présenté comme une statistique de cohorte, jamais comme une prédiction
individuelle. C'est une décision de #10, pas de #9.

## À faire confirmer par un référent médical

- `S+` désigne-t-elle bien le caractère **symptomatique pré-opératoire** ? C'est l'entrée qui
  manque à la table de règles de #4, et rien dans les données ne tranche.
- Sur `Hématomes`, une cellule vide vaut-elle « pas d'hématome » ou « non renseigné » ?
- Les 12 discordances de sexe : erreur de saisie du registre, ou mauvais code d'étude ?
