# DeepBridge

DeepBridge est un prototype académique d'aide à l'analyse des **sténoses carotidiennes**
(rétrécissement des artères carotides, facteur de risque majeur d'AVC) à partir de séries
DICOM (angioscanner cervical).

> **DeepBridge n'est pas un dispositif médical.** Il ne pose aucun diagnostic. Toute sortie
> de l'application est une proposition soumise à la validation d'un médecin. Voir
> [Avertissement](#avertissement).

Master 2 MBDS — TPI 2025/2026. Membres : Xan BRION, Valentin TEXIER, Félix CABANEL.

## État actuel

Le dépôt a été entièrement refondu à partir d'un premier prototype (WinForms + Flask,
dupliqué en plusieurs projets). Le détail de cette refonte — audit de l'existant, décisions
prises, mapping ancien → nouveau — est conservé dans
[`docs/HISTORY.md`](docs/HISTORY.md) à titre de trace historique.
L'état d'origine complet (WinForms x2, ancienne version de l'API) reste accessible via le tag
Git `legacy-pre-refactor`.

| Module | Rôle | Techno | État |
|---|---|---|---|
| [`desktop/src/DeepBridge.Desktop/`](desktop/src/DeepBridge.Desktop/) (`DeepBridge.Desktop`) | Visualiseur DICOM 2D/3D multiplateforme | C#, .NET 10, Avalonia | Lecture, aperçu, fenêtrage, analyse automatique des carotides, rendu 3D (OpenGL) |
| [`desktop/src/DeepBridge.Dicom/`](desktop/src/DeepBridge.Dicom/) | Calcul DICOM pur : fenêtrage, détection du cou, volume 3D. **Aucune dépendance externe** | C#, .NET 10 | Testé (xUnit) |
| [`backend/`](backend/) | Segmentation des carotides (U-Net) + degrés de sténose NASCET/ECST | Python (Poetry), FastAPI, TensorFlow, OpenCV | API contractualisée (OpenAPI), testée (pytest) |
| [`contracts/`](contracts/) | Contrat HTTP entre `desktop/src/DeepBridge.Desktop` et `backend` | OpenAPI (NSwag) | Source de vérité, client C# généré |

**Ce qui fonctionne de bout en bout aujourd'hui :** ouvrir une série DICOM dans le
visualiseur, la parcourir en 2D, ajuster le fenêtrage, visualiser un rendu 3D du volume — et
voir l'analyse des carotides se faire seule, sans appuyer sur quoi que ce soit.

L'API calcule les deux degrés de sténose standards, **NASCET et ECST, en millimètres**
(objectif O2) : `POST /api/v2/detect-stenosis` prend les coupes cadrées et leur échelle en
mm par pixel, et retourne les deux pourcentages côte à côte par carotide, avec les diamètres
dont ils sont issus. L'heuristique en pixels de la V1 est abandonnée.

À partir de ce degré NASCET, l'API produit une **conduite à tenir par carotide** (objectif
O3, filet de sécurité) : `recommendation_{left,right}`, issue de la table de règles
déclarative et versionnée `backend/src/domain/rules.yaml`. Chaque sortie porte la règle
qui l'a produite et la version de la table. **Ces seuils sont un squelette de travail non
validé cliniquement**, à faire relire par un référent médical — cf. [Avertissement](#avertissement).
Les entrées `symptomatic`, `patient_age_years` et `patient_sex` sont optionnelles ; absentes,
elles ne sont pas remplacées par une valeur supposée : la sortie vaut « avis spécialisé requis ».

**L'analyse part seule à l'ouverture de l'étude, sans aucun geste.** La coupe s'affiche
immédiatement — curseur et fenêtrage répondent tout de suite — pendant qu'une seule chaîne
enchaîne en arrière-plan région cervicale → segmentation → mesures. Quand c'est prêt, **les
carotides apparaissent en contour rouge sur la coupe** et le panneau latéral se remplit :
NASCET et ECST côte à côte, la conduite à tenir avec la règle et la version de table qui
l'ont produite, les avertissements. La plage retenue devient la plage courante ; les bornes
Min/Max restent en réglage fin, et « Relancer l'analyse » rejoue après correction manuelle.

L'URL du service se règle par `DEEPBRIDGE_API_URL` (défaut `http://localhost:8000`).
**Le déclenchement automatique est conditionné à une URL en loopback** : hors de la machine,
l'envoi redevient une action explicite (cf. `docs/HISTORY.md`, annexe *Cadre réglementaire*, §4).

**Ce qui a été fait depuis :** une campagne d'annotation a produit la vérité terrain qui
manquait, le U-Net a été ré-entraîné (**v3**, celui que le service charge), et les degrés
produits ont été confrontés au registre opératoire du dataset CHU Nice.

> **⚠️ Les pourcentages de sténose affichés ne sont toujours pas exploitables en l'état, mais
> plus pour la même raison.** La segmentation, elle, tient : le modèle hérité obtenait
> **Dice 0,027** contre la vérité terrain, v3 obtient **0,741**, et les coupes où NASCET
> portait sur le mauvais vaisseau sont passées de 37,1 % à **4,3 %**.
>
> Ce qui reste faux, c'est la **sévérité** : confronté au registre opératoire — où tous les
> patients ont été opérés, donc avaient au moins une carotide serrée — le produit ne place que
> **2 études sur 7** au seuil chirurgical de 70 %. La cause est en amont du modèle : les
> annotations dont il apprend ne peuvent pas exprimer plus de 50 % de sténose. Les chiffres,
> les modes d'échec et les pistes écartées sont dans `docs/HISTORY.md`, annexe *Modèle*.

**Ce qui a été écarté, mesures à l'appui :** la recommandation *apprise* sur les issues
opératoires du dataset (la cible du brief pour O3). Le tableur clinique a bien été apparié
aux études DICOM, mais il ne dit pas quel côté a été opéré, ne contient que des patients
opérés, et laisse 121 cas exploitables pour 12 complications. Le raisonnement complet et les
chiffres sont dans `docs/HISTORY.md`, annexe *Dataset* ; la table de règles NASCET reste la
réponse livrée pour O3.

Le reste du travail en cours est suivi dans les [issues GitHub](https://github.com/Master-2-MIAGE-MBDS-ANTENNES/tpi-estia-25-26-deepbidge-groupe1/issues) du dépôt
plutôt que dans ce README.

## Structure du dépôt

```
deepbridge/
├── backend/                       # Service Python — FastAPI + U-Net
│   ├── src/
│   │   ├── domain/                # Cœur métier : NASCET/ECST, table de règles. Aucune dépendance.
│   │   ├── application/           # Cas d'usage + ports (ce que le métier attend du dehors)
│   │   └── infrastructure/
│   │       ├── http/              # Adaptateur entrant : FastAPI (app, routes, schémas)
│   │       └── ml/                # Adaptateur sortant : TensorFlow, pixels, masques
│   ├── models/                    # Poids du U-Net (Git LFS) — v3 en service, v2 comme témoin
│   ├── training/                  # Hors service : étiquetage, relecture, entraînement, mesure
│   ├── tools/                     # Hors service : mesure du dataset et du registre clinique
│   └── tests/
├── desktop/                       # Client lourd .NET
│   ├── src/
│   │   ├── DeepBridge.Dicom/      # Calcul pur — zéro PackageReference, et c'est le sujet
│   │   └── DeepBridge.Desktop/    # App Avalonia + lecture DICOM : src/Presentation, src/Infrastructure
│   ├── tools/                     # Harnais de calibration + annotations de référence
│   └── tests/
├── contracts/                     # openapi.yaml (source de vérité) + CHANGELOG.md des ruptures
├── docs/                          # Guides 3D, historique
├── data/                          # Échantillon versionné + dataset complet local ignoré
├── DeepBridge.slnx                # Solution .NET (les quatre projets de desktop/)
├── rapport_DeepBridge_Texier_Cabanel_Brion.pdf  # Rapport académique final
└── README.md
```

Cinq dossiers structurent la racine et chacun a un propriétaire évident : le back, le
front, ce qui est **entre** les deux (`contracts/`), ce qui parle des deux (`docs/`), et les
données (`data/`). Seul l'échantillon `data/sample` est versionné ; le dataset complet reste
ignoré. Tout le reste — poids du modèle, scripts, annotations — vit chez celui qui s'en sert.

Le découpage interne est décrit dans `docs/HISTORY.md`, annexe *Architecture* : trois
couches, une seule direction de dépendance, et les deux tests qui l'empêchent de dériver.

## Démarrage rapide

Le dépôt contient dans `data/sample` une série de **603 coupes DICOM** suffisante pour une
démonstration locale. Le dataset CHU Nice complet n'est pas nécessaire.

### Démonstration locale en deux terminaux

Prérequis : Git LFS, Python 3.12 ou 3.13, Poetry, .NET SDK 10 et un environnement graphique.

Après le clone, récupérer les poids du modèle puis démarrer l'API :

```bash
git lfs install
git lfs pull
cd backend
poetry install
poetry run uvicorn infrastructure.http.app:create_app --factory --app-dir src
```

Garder ce terminal ouvert. Quand le démarrage est terminé, vérifier le service :

```bash
curl http://127.0.0.1:8000/api/v2/health
```

Dans un second terminal, depuis la racine du dépôt :

```bash
dotnet run --project desktop/src/DeepBridge.Desktop/DeepBridge.Desktop.csproj
```

Dans l'application, sélectionner **`data/sample`**, choisir l'unique série puis l'ouvrir.
La vue 2D apparaît immédiatement ; l'analyse carotidienne se remplit lorsque l'API a terminé.
Le bouton 3D construit ensuite le volume. Les premiers chargements peuvent prendre quelques
secondes.

Si l'API ne charge pas le modèle, vérifier que `backend/models/*.h5` contient les vrais
objets LFS et non des pointeurs de quelques octets :

```bash
git lfs ls-files
```

La procédure complète avant remise est dans [`docs/REMISE.md`](docs/REMISE.md).

### Visualiseur desktop (`desktop/src/DeepBridge.Desktop`)

Prérequis : .NET SDK 10+, environnement graphique (Windows/Linux/macOS).

```bash
dotnet run --project desktop/src/DeepBridge.Desktop/DeepBridge.Desktop.csproj
```

Ou en ciblant la solution complète (les quatre projets) :

```bash
dotnet build DeepBridge.slnx
dotnet test DeepBridge.slnx
```

Dans l'application : sélectionner un dossier parent contenant des sous-dossiers de séries
DICOM (`*.dcm`), choisir une série, ouvrir le visualiseur. L'analyse démarre seule ; les
coupes se parcourent et le fenêtrage se règle pendant qu'elle tourne. Le rendu 3D reste un
bouton.

Pour l'analyse des carotides, le service IA ci-dessous doit tourner. L'URL locale par défaut
est `http://localhost:8000`. Pour la définir explicitement :

```bash
# Bash
DEEPBRIDGE_API_URL=http://localhost:8000 dotnet run --project desktop/src/DeepBridge.Desktop/DeepBridge.Desktop.csproj
```

```powershell
# PowerShell
$env:DEEPBRIDGE_API_URL = "http://localhost:8000"
dotnet run --project desktop/src/DeepBridge.Desktop/DeepBridge.Desktop.csproj
```

### Service IA (`backend`)

Prérequis : [Poetry](https://python-poetry.org/), Python 3.12 ou 3.13, [Git LFS](https://git-lfs.com/)
(les poids du modèle sous `backend/models/*.h5` sont versionnés en LFS — sans lui, ce sont des
fichiers pointeurs de quelques octets et le service échoue à charger le modèle).

```bash
git lfs install && git lfs pull   # une fois, si le dépôt a été cloné sans Git LFS installé

cd backend
poetry install
poetry run uvicorn infrastructure.http.app:create_app --factory --reload --app-dir src
```

L'API écoute par défaut sur `http://127.0.0.1:8000` (docs interactives sur `/docs`).

`poetry install` crée l'environnement dans **`backend/.venv`** (`poetry.toml`), pas dans le
cache global : VS Code le détecte seul, et déplacer le dossier ne l'orpheline plus. Toujours
lancer via `poetry run` ou cet interpréteur — le Python global n'a pas `uvicorn`.

Endpoints (cf. [`contracts/openapi.yaml`](contracts/openapi.yaml)) :

- `GET /api/v2/health` — vivacité + état du modèle
- `POST /api/v2/detect-stenosis` — coupes (PNG base64) + `pixel_spacing_mm` → masques de
  segmentation + `left` / `right` portant `nascet_percent` et `ecst_percent` (mm)

Qualité :

```bash
poetry run ruff check .
poetry run ruff format .
poetry run mypy
poetry run pytest --cov
```

## Dataset CHU Nice (optionnel, pour tester avec de vraies séries)

Le dataset anonymisé (~35 Go) n'est **pas** dans le dépôt Git — ni en clair ni via Git LFS,
son poids dépasserait largement les quotas gratuits. Il est partagé par Gregory Galli sur
OneDrive (compte Microsoft 365 unice.fr) :

[Lien de partage OneDrive — dataset_chu_nice_2020_2021.zip](https://unice-my.sharepoint.com/shared?listurl=https%3A%2F%2Funice-my.sharepoint.com%2Fpersonal%2Fgregory_galli_unice_fr%2FDocuments&id=%2Fpersonal%2Fgregory_galli_unice_fr%2FDocuments%2FMBDS_DATASETS_PROJETS%2FDatasets%2Fdataset_chu_nice_2020_2021.zip&parent=%2Fpersonal%2Fgregory_galli_unice_fr%2FDocuments%2FMBDS_DATASETS_PROJETS%2FDatasets&shareLink=1%2C1&ga=1)

Marche à suivre (une fois par personne, aucun outil à installer) :

1. Ouvrir le lien ci-dessus et télécharger `dataset_chu_nice_2020_2021.zip` (~37 Go).
2. Extraire l'archive dans `data/` à la racine du dépôt.
3. **L'archive en contient d'autres.** Chaque étude est un `.cab` séparé, que le `.zip` ne
   déplie pas. Sans cette seconde extraction, seules 9 études sur 150 sont exploitables :

   ```powershell
   Get-ChildItem data\dataset_chu_nice_2020_2021\scan\*.cab | ForEach-Object {
     $dest = $_.FullName -replace '\.cab$',''
     New-Item -ItemType Directory -Force $dest | Out-Null
     expand.exe $_.FullName -F:* $dest | Out-Null
   }
   ```

Prévoir **~65 Go libres** après extraction complète (le `.zip` peut être supprimé ensuite).

Le dossier `data/` est entièrement ignoré par Git (cf. `.gitignore`) : rien de ce qui y est
extrait ne peut être commité par erreur.

### Ce qu'il y a dedans

```
data/dataset_chu_nice_2020_2021/
├── BaseCarotideAnonymisée.xlsx     # table clinique anonymisée (une ligne par patient)
└── scan/
    ├── <étude>_CT.cab              # l'archive
    └── <étude>_CT/                 # son contenu, une fois dépliée
        └── <étude>/
            └── <UID de série>/
                └── *.dcm
```

**150 études**, 158 séries d'au moins 40 coupes, 138 008 fichiers DICOM au total.

Une étude contient plusieurs séries (crâne, reformats MIP, comptes rendus). **La seule qui
porte les carotides est celle dont le `SeriesDescription` (0008,103E) commence par `TSA`**
— troncs supra-aortiques. Les autres sont à ignorer : un crâne ou un thorax n'a pas de
bifurcation carotidienne.

Caractéristiques typiques d'une série TSA : 500 à 1 400 coupes de 512×512, épaisseur
0,625 mm, `PixelSpacing` de 0,41 à 0,55 mm (carré sur toutes les séries observées), du haut
du crâne à la crosse aortique.

Le tableur se rattache aux études par sa colonne `CODES` (149 des 150 études appariées, dont
121 portent une série carotidienne). Colonnes, sémantique, effectifs et limites du dataset :
`docs/HISTORY.md`, annexe *Dataset*, mesuré par `backend/tools/dataset-linkage.py`.

### Outil de validation (`desktop/tools/neck-validation.cs`)

Application .NET « file-based » (pas de `.csproj`, hors solution — elle dépend du dataset,
qui n'est pas dans le dépôt) :

```bash
dotnet run desktop/tools/neck-validation.cs -- survey  <racine scan>              # inventaire des séries
dotnet run desktop/tools/neck-validation.cs -- profile <racine scan> <sortie> [n] [saut]
dotnet run desktop/tools/neck-validation.cs -- sweep   <sortie> <annotations.csv>
```

`profile` ne lit les pixels qu'une fois et met en cache, par coupe, un histogramme des
niveaux de gris (n'importe quel seuil d'air se recalcule ensuite par somme préfixe) plus une
reconstruction coronale graduée servant de support d'annotation. `sweep` rejoue ces courbes
à travers `NeckDetectionService.SelectNeckRange` — le vrai code, pas une réimplémentation —
pour toutes les combinaisons de seuils. Voir `docs/HISTORY.md` pour la calibration retenue.

## Principes d'architecture

1. **Une responsabilité, un module.** Un module fait une chose. Un fichier de 1000 lignes
   est un bug de conception.
2. **Le contrat avant le code.** `contracts/openapi.yaml` fait foi. Le client C#
   (`desktop/src/DeepBridge.Desktop/src/Infrastructure/Api/StenosisApiClient.Generated.cs`) est généré (NSwag), jamais
   écrit à la main.
3. **Le domaine ne dépend de rien.** Les règles cliniques (`backend/src/domain/`)
   n'importent ni FastAPI, ni TensorFlow, ni le système de fichiers. Elles sont testables en
   microsecondes.
4. **Les dépendances pointent vers l'intérieur.** UI → Core → Domaine. Jamais l'inverse.
5. **Aucune logique métier dans l'UI.** Un `.axaml.cs` orchestre, il ne calcule pas ; c'est
   le rôle du ViewModel et de `DeepBridge.Dicom`.
6. **Zéro duplication de la logique décisionnelle entre C# et Python.** Une règle qui décide
   vit à un seul endroit — le crop cervical en C# (le client détient déjà la série),
   NASCET/ECST et la recommandation en Python (c'est là que sont les masques). La duplication
   *structurelle*, elle, est inévitable et assumée : les tags DICOM, le schéma OpenAPI et les
   modèles Pydantic décrivent les mêmes données trois fois. Ce qui la tient honnête, c'est que
   deux des trois sont générés ou vérifiés depuis le contrat (client NSwag, test
   contrat ↔ service), jamais recopiés à la main.

## Outillage

| Domaine | Outil | Rôle |
|---|---|---|
| Python — lint + format | **Ruff** | Remplace black, isort, flake8, pyupgrade |
| Python — types | **mypy** (`strict` sur `domain/`) | Les règles cliniques ne tolèrent pas un `None` surprise |
| Python — tests | **pytest** + `pytest-cov` | — |
| Python — dépendances | **Poetry** + `pyproject.toml` | Choix explicite de l'équipe (pas `uv`) |
| C# — format | **`.editorconfig`** + `dotnet format` | Natif, rien à installer |
| C# — qualité | Analyzers Roslyn + `TreatWarningsAsErrors` (Release) | Un warning ignoré est permanent |
| C# — tests | **xUnit** | — |
| C# — client API | **NSwag** depuis `openapi.yaml` | Pas de client HTTP écrit à la main |
| Hooks Git | **pre-commit** (`.pre-commit-config.yaml`) | Un seul outil pour les deux langages |
| Secrets | **gitleaks** (via pre-commit) | — |
| CI | **GitHub Actions** (`.github/workflows/ci.yml`) | Jobs `python` et `dotnet` sur PR vers `main` |
| Gros fichiers | **Git LFS** (`.gitattributes`) | `backend/models/*.h5` |

Installer les hooks une fois après clone :

```bash
pip install pre-commit
pre-commit install
```

## Standards de code

**Transversal**

- Nommage explicite.
- Un fichier > 400 lignes ⇒ justification en revue, ou découpage.
- Une fonction > 50 lignes ⇒ découpage.
- Aucun secret, aucun chemin absolu, aucune donnée patient dans le code ou les logs.
- Erreurs explicites. `except Exception: pass` et `catch { }` sont refusés en revue.
- Pas de fichier `.bak` : c'est à ça que sert Git.
- Toute constante clinique (seuil, pourcentage) est nommée et documentée. Aucun nombre magique.

**Python**

- Ruff avec la configuration du dépôt, aucune exception locale sans commentaire justificatif.
- Annotations de type sur toute fonction publique. `domain/` en mypy strict.
- `domain/` n'importe ni FastAPI, ni TensorFlow, ni `os.path`. Fonctions pures.
- Docstrings sur tout ce qui touche au calcul clinique, avec la référence de la méthode.

**C#**

- `Nullable` activé sur tous les projets. `TreatWarningsAsErrors` en Release.
- `dicom-core` ne référence aucun paquet UI (Avalonia, WinForms, System.Drawing).
- Les ViewModels orchestrent, ils ne calculent pas.
- `async`/`await` de bout en bout, jamais de `.Result` ni de `.Wait()`.

**Tests — exigence minimale**

| Zone | Exigence |
|---|---|
| `backend/src/domain/` | Tests exhaustifs, cas limites inclus (division par zéro, entrée manquante, masque vide) |
| `desktop/src/DeepBridge.Dicom/src/Neck/` | Tests sur séries réelles anonymisées |
| `desktop/src/DeepBridge.Desktop/src/Infrastructure/Reading/` | Tests sur DICOM malformés |
| UI (`desktop/src/DeepBridge.Desktop/src/Presentation/Views/`) | Non requis |

Une PR qui touche `domain/` sans test est refusée.

## Git et CI

**Branches** — `main` protégée, aucun push direct. `feat/<sujet>`, `fix/<sujet>`,
`refactor/<sujet>`, `docs/<sujet>`.

**Commits** — [Conventional Commits](https://www.conventionalcommits.org/).

```
feat(stenosis): calcul NASCET et ECST en millimètres
fix(api): rejeter les requêtes sans pixel_spacing
refactor(dicom-core): extraire la reconstruction volumique de Dicom3D
```

**Pull requests** — 1 approbation minimum, aucun auto-merge, CI verte obligatoire, périmètre
unique (une PR qui refactore *et* ajoute une fonctionnalité est renvoyée). Contrat OpenAPI à
jour ? Tests ajoutés ? Secret ou donnée patient introduit ?

**Hooks pre-commit** — bloquants : Ruff (lint + format), `dotnet format --verify-no-changes`,
gitleaks, fin de fichier / espaces en fin de ligne, blocage des gros fichiers hors LFS.

**CI** (`.github/workflows/ci.yml`) — deux jobs sur PR vers `main` :

| Job | Étapes |
|---|---|
| `python` | `poetry install` → `ruff check` → `ruff format --check` → `mypy` → `pytest --cov` |
| `dotnet` | `dotnet restore` → `dotnet format --verify-no-changes` → `dotnet build -warnaserror` → `dotnet test` |

Un job rouge bloque le merge. Aucun contournement.

## Contrat HTTP (`contracts/openapi.yaml`)

`openapi.yaml` est la source de vérité du transport entre `desktop/src/DeepBridge.Desktop` et
`backend`. Le client C# en est généré (NSwag), jamais écrit à la main.

Règles non négociables :

- Tout pourcentage est nommé (`nascet_`, `ecst_`, `_heuristic_`). Jamais de `stenosis_percent` nu.
- Un calcul impossible produit une erreur explicite, jamais `0.0` en silence.
- `warnings[]` remonte les dégradations non bloquantes (coupes ignorées, confiance basse).
- Toute rupture de compatibilité ⇒ nouvelle version d'URL + entrée dans
  [`contracts/CHANGELOG.md`](contracts/CHANGELOG.md).
- `pixel_spacing_mm` est obligatoire en entrée depuis la V2 (objectif O2) : absent ou non
  positif ⇒ `422`, jamais de repli silencieux sur des pixels. Il décrit **les images
  envoyées**, pas la grille d'acquisition : un client qui redimensionne ses coupes applique
  le même rapport au spacing (#34).

Deux garde-fous rendent ces règles vérifiables, parce qu'une source de vérité que rien ne
vérifie n'en est pas une :

- **Contrat → client C#.** La CI régénère le client et échoue si le fichier committé diffère.
  Après toute modification du contrat : `cd contracts && nswag run nswag.json`.
- **Contrat ↔ service.** `backend/tests/test_contract.py` compare le schéma servi par
  FastAPI au `openapi.yaml` : chemins, méthodes, codes de statut, noms de propriétés, et
  garantie de présence des champs promis en sortie. Comparaison ciblée, pas égalité stricte —
  descriptions et exemples ont le droit de diverger.

## Sécurité du service `ai-api`

| Point | Règle |
|---|---|
| Aucun chemin serveur exposé | Le client n'envoie que des images. Jamais de chemin. |
| CORS | Origines explicites en configuration (`AI_API_ALLOWED_ORIGINS`). Jamais `*`. |
| Taille de requête | Plafond en octets et en nombre de coupes. |
| Mode debug | `debug` jamais activé hors machine locale. Serveur ASGI de production. |
| Erreurs | Message générique au client, stack complète dans les logs serveur. |
| Logs | Aucune donnée identifiante patient (nom, ID, date de naissance). |
| Secrets | Variables d'environnement. `gitleaks` en pre-commit. |

## Documentation complémentaire

- [`docs/HISTORY.md`](docs/HISTORY.md) — journal des décisions (audit de l'existant,
  décisions prises, mapping ancien → nouveau) suivi de quatre annexes de référence :
  *Architecture* (découpage en couches), *Dataset* (ce que contient le dataset CHU Nice et
  ce qu'on peut en tirer), *Cadre réglementaire* (RGPD / HDS / MDR sur deux régimes) et
  *Modèle* (fiabilité mesurée du U-Net, v2 → v3).
- [`docs/3d viewer.md`](docs/3d%20viewer.md) — guide fonctionnel et technique du
  visualiseur 3D.
- [`docs/presentation_3d.md`](docs/presentation_3d.md) — rapport académique du rendu 3D.
- [`rapport_DeepBridge_Texier_Cabanel_Brion.pdf`](rapport_DeepBridge_Texier_Cabanel_Brion.pdf)
  — rapport académique final.
- [`contracts/CHANGELOG.md`](contracts/CHANGELOG.md) — historique des
  ruptures de compatibilité du contrat HTTP.
- [Issues GitHub](https://github.com/Master-2-MIAGE-MBDS-ANTENNES/tpi-estia-25-26-deepbidge-groupe1/issues) — travail restant et dette technique connue.

## Avertissement

DeepBridge est un projet académique. Il n'est ni certifié dispositif médical, ni validé
cliniquement, et ne doit pas être utilisé pour une décision thérapeutique réelle. Les seuils
et règles présentés dans la documentation du dépôt sont des hypothèses de travail destinées à
être revues par un référent médical.
