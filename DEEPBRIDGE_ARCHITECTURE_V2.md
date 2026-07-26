# DeepBridge — Architecture V2

> Document de référence de la refonte. Toute PR qui contredit ce document est refusée,
> ou ce document est modifié d'abord.

**Statut :** cible de refonte
**Équipe :** 3 ingénieurs — Master 2 MBDS
**Remplace :** `tpi-deepbridge-24-25-itu-groupe1/`, `Visualisation-CrossPlateform/`, `StenoseDetection_U-Net/`

---

## 1. Résumé métier

DeepBridge est une application d'aide au diagnostic des **sténoses carotidiennes**
(rétrécissement des artères carotides, facteur de risque majeur d'AVC).

Le praticien ouvre un dossier patient DICOM (angioscanner cervical), l'application
visualise la série en 2D et 3D, isole la région du cou, segmente les carotides par
réseau de neurones, quantifie le degré d'obstruction et propose une conduite à tenir.

**DeepBridge est un outil d'aide à la décision. Il ne pose aucun diagnostic.**
Toute sortie de l'application est une proposition soumise à la validation d'un médecin.

### 1.1 Objectifs de base (à stabiliser)

| # | Objectif | État actuel |
|---|---|---|
| B1 | Lecture et visualisation fluide des séries DICOM 2D/3D (C# / Avalonia / OpenGL) | Fonctionnel mais dupliqué en 2 projets |
| B2 | Segmentation des carotides par U-Net | Fonctionnel, API non sécurisée |

### 1.2 Objectifs cliniques V2

#### O1 — Isolation de la région cervicale (crop)

**Problème.** Aujourd'hui la série entière (crâne compris) est envoyée au modèle.
Coût inutile, et bruit anatomique qui dégrade la segmentation.

**Cible.** Détecter algorithmiquement la plage de coupes correspondant au cou,
directement depuis la série DICOM, **côté client**.

**Base existante.** `NeckDetectionService.cs` — heuristique du ratio de pixels vides
(l'air autour du cou est plus abondant qu'autour du crâne ou du thorax).
À conserver, mais : seuils sortis du code, tests sur données réelles, calibration documentée.

**Critère d'acceptation.** Sur le jeu de validation, la plage détectée contient la
bifurcation carotidienne dans ≥ 95 % des cas.

#### O2 — Calcul du degré de sténose

**Problème.** La formule actuellement en production est
`1 - sqrt(aire / aire_max)`, moyennée sur les coupes.
**Ce n'est ni NASCET ni ECST.** C'est une heuristique sans fondement clinique,
calculée en **pixels**, qui n'utilise jamais `PixelSpacing`.
Elle est **abandonnée**, pas corrigée.

**Cible.** Deux ratios standards, calculés en **millimètres**.

Depuis le masque de segmentation, on extrait par coupe le diamètre de la lumière
résiduelle. Soit :

- `D_sténose` : diamètre minimal de la lumière au niveau de la lésion
- `D_distal` : diamètre de la lumière de la carotide interne **distale**, en aval,
  là où l'artère a retrouvé un calibre normal
- `D_bulbe` : diamètre estimé du bulbe carotidien **au niveau de la lésion**

```
NASCET (%) = (1 - D_sténose / D_distal) × 100
ECST   (%) = (1 - D_sténose / D_bulbe)  × 100
```

**Les deux sont rapportés côte à côte.** Ils ne sont pas interchangeables :
ECST donne systématiquement une valeur plus élevée que NASCET pour la même lésion.
Afficher un pourcentage sans nommer sa méthode est une faute.

**Contraintes d'implémentation, non négociables :**

- Toute mesure est convertie en mm via `PixelSpacing` (`0028,0030`).
  **Les deux composantes** du tag sont utilisées — les pixels ne sont pas garantis carrés.
- Si `PixelSpacing` est absent du DICOM, le calcul **échoue explicitement**.
  Il ne retombe jamais sur des pixels.
- Chaque résultat porte un indice de confiance et le nombre de coupes exploitées.
- `D_distal` ou `D_bulbe` nul ou non mesurable ⇒ erreur remontée, jamais `0.0`.

#### O3 — Recommandation patient

**Cible.** Croiser le degré de sténose avec les métadonnées DICOM du patient
(âge, sexe) et le caractère symptomatique pour produire une conduite à tenir.

**Prérequis technique.** `DicomMetadata` ne lit actuellement **ni `PatientAge`
(`0010,1010`) ni `PatientBirthDate` (`0010,0030`)**. Ces tags doivent être ajoutés
en premier, sans quoi O3 est bloqué.

**Forme.** Table de règles déclarative et versionnée, pas de `if` imbriqués dans le code.

```
sténose NASCET  |  symptomatique  |  recommandation
----------------|-----------------|---------------------------------------
< 50 %          |  indifférent    |  traitement médical, surveillance
50–69 %         |  oui            |  discussion pluridisciplinaire
50–69 %         |  non            |  traitement médical, contrôle à 6 mois
>= 70 %         |  oui            |  revascularisation à envisager, avis chirurgical
>= 70 %         |  non            |  avis spécialisé
```

> Les seuils ci-dessus sont un **squelette de travail**, à valider par un référent
> médical avant toute utilisation. Ils ne constituent pas une recommandation clinique.
> L'âge et le sexe modulent la balance bénéfice/risque et doivent apparaître dans la
> table finale.

**Contraintes :**

- Chaque sortie porte la règle qui l'a produite (`rule_id`) et sa version — traçabilité.
- Aucune règle ne s'applique ⇒ `"avis spécialisé requis"`, jamais de valeur par défaut silencieuse.
- Toute sortie est accompagnée de la mention d'aide à la décision non diagnostique.

---

## 2. Audit de l'existant

### 2.1 Ce qui existe

| Dossier | Contenu | Verdict |
|---|---|---|
| `tpi-deepbridge-24-25-itu-groupe1/` | WinForms .NET 8 + copie de l'IA | **Supprimer** |
| `Visualisation-CrossPlateform/` | Avalonia + `DeepBridge.Core` + WinForms legacy | **Extraire puis supprimer** |
| `StenoseDetection_U-Net/` | Flask + `.h5` + notebook | **Réécrire** |

### 2.2 Défauts majeurs

**Duplication.** `RenderDicomForm.cs`, `Dicom3D.cs`, `DicomReader.cs`,
`DicomProcessor.cs`, `CoreExtension.cs` sont **identiques à la ligne près** entre les
deux projets C#. `DicomViewerForm.cs` a divergé de 365 lignes : fork silencieux, les
deux versions sont "vivantes", personne ne sait laquelle fait foi.
Le modèle `carotide_detector_v2.h5` (23 Mo) est présent deux fois.

**Hygiène Git.** 91 fichiers `bin/`, `obj/`, `.vs/`, `.idea/` versionnés.
`.gitignore` racine = 7 lignes couvrant macOS et Jupyter, **aucune règle .NET ou Python**.
`DicomViewerForm_BACKUP.cs.bak` et `_BACKUP_AUTO.cs.bak` committés — versioning manuel
par copie de fichier, dans un dépôt Git. `.git` pèse 43 Mo.

**Structure.** `DicomViewerForm.cs` (1331 lignes) et `RenderDicomForm.cs` (1259 lignes)
mélangent UI, parsing DICOM, rendu OpenGL et appels HTTP dans un seul fichier.
Un dossier nommé `Misc/` contient `DicomProcessor.cs` **et** `DicomProcessor2.cs`.
La solution Avalonia référence 3 projets dont le WinForms legacy : l'entrypoint réel
est indéterminable.

**Sécurité — corrections prioritaires.**

| Faille | Emplacement | Impact |
|---|---|---|
| `debug=True` + `host='0.0.0.0'` | `flask_api.py:401` | Console Werkzeug exposée → **RCE** |
| `dicom_folder` fourni par le client, lu sur le serveur | `flask_api.py:302` | **Path traversal**, lecture arbitraire du FS |
| `CORS(app)` sans origine | `flask_api.py:20` | Toute page web peut appeler l'API |
| `except Exception as e: jsonify(str(e))` | partout | Fuite de chemins et de stack traces |
| Aucune limite de taille d'upload | tous les endpoints | Épuisement mémoire trivial |

**Dépendances.** `requirements.txt` = 4 lignes non pinnées, **sans `flask`,
`flask-cors`, `pydicom` ni `pillow`** : l'API ne démarre pas avec ce fichier.
Un second `requirements_api.txt` existe ailleurs — deux sources de vérité.

**Contrat.** `config.ini` lu au niveau module avec un chemin relatif : le comportement
dépend du répertoire courant. `StenosisApiClient.cs` est un client HTTP écrit à la main,
désynchronisé de l'API sans que rien ne le signale.

**Logique métier dispersée.** La détection du cou existe en C#
(`NeckDetectionService`, heuristique du ratio de vide) **et** en Python
(`center_slice ± 30` codé en dur). Deux implémentations incohérentes de la même règle.

**Modèle.** `DicomMetadata` charge l'intégralité des `PixelData` en `List<byte>` pour
chaque coupe : la série complète réside en RAM. `PixelSpacing` ne conserve que sa
première composante. `PatientAge` et `PatientBirthDate` ne sont pas lus.

**Absent.** Aucun test automatisé, aucune CI, aucun Dockerfile, aucun linter, aucun
formateur, aucun `.editorconfig`. `main.ipynb` est versionné avec ses sorties et
constitue la seule trace de l'entraînement.

---

## 3. Architecture cible

### 3.1 Principes

1. **Une responsabilité, un module.** Un module fait une chose. Un fichier de 1000
   lignes est un bug de conception.
2. **Le contrat avant le code.** `openapi.yaml` fait foi. Le client C# est généré.
3. **Le domaine ne dépend de rien.** Les règles cliniques (`domain/`) n'importent ni
   Flask, ni TensorFlow, ni le système de fichiers. Elles sont testables en microsecondes.
4. **Les dépendances pointent vers l'intérieur.** UI → Core → Domaine. Jamais l'inverse.
5. **Aucune logique métier dans l'UI.** Un `.axaml.cs` orchestre, il ne calcule pas.
6. **Zéro duplication entre C# et Python.** Une règle métier vit à un seul endroit.

### 3.2 Arborescence

```
deepbridge/
│
├── apps/
│   └── desktop/                          # Client lourd Avalonia — UI SEULE
│       ├── src/
│       │   ├── Views/                    # .axaml — déclaratif uniquement
│       │   ├── ViewModels/               # Orchestration, binding
│       │   ├── Rendering/                # Rendu OpenGL / OpenTK
│       │   └── Services/                 # Client API généré, DI
│       ├── tests/
│       └── DeepBridge.Desktop.csproj
│
├── packages/
│   ├── dicom-core/                       # Lib C# — cœur DICOM, zéro UI
│   │   ├── src/
│   │   │   ├── Models/                   # DicomMetadata, DicomSeries
│   │   │   ├── Reading/                  # Lecture, tri, validation de série
│   │   │   ├── Imaging/                  # Windowing, niveaux de gris
│   │   │   ├── Neck/                     # O1 — détection région cervicale
│   │   │   └── Volume/                   # Reconstruction 3D
│   │   ├── tests/                        # xUnit
│   │   └── DeepBridge.DicomCore.csproj
│   │
│   └── contracts/                        # SOURCE DE VÉRITÉ du contrat HTTP
│       ├── openapi.yaml
│       └── CHANGELOG.md
│
├── services/
│   └── ai-api/                           # Service Python — FastAPI
│       ├── api/
│       │   ├── main.py                   # App, middlewares, CORS strict
│       │   ├── routes.py                 # Endpoints — I/O uniquement
│       │   └── schemas.py                # Modèles Pydantic
│       ├── domain/                       # LOGIQUE MÉTIER PURE — 0 dépendance IO
│       │   ├── stenosis.py               # O2 — NASCET / ECST
│       │   ├── recommendation.py         # O3 — moteur de règles
│       │   └── rules.yaml                # O3 — table de règles versionnée
│       ├── inference/
│       │   ├── model.py                  # Chargement U-Net, singleton
│       │   ├── preprocess.py             # CLAHE, resize, normalisation
│       │   └── postprocess.py            # Masque → contours → diamètres
│       ├── training/                     # Hors runtime de production
│       │   └── train_unet.ipynb
│       ├── tests/                        # pytest
│       ├── Dockerfile
│       └── pyproject.toml
│
├── models/                               # Poids — Git LFS, une seule copie
│   └── carotide_detector_v2.h5
│
├── docs/
│   ├── DEEPBRIDGE_ARCHITECTURE_V2.md     # ce document
│   ├── CLINICAL_RULES.md                 # justification des seuils O2/O3
│   └── adr/                              # décisions d'architecture
│
├── .github/workflows/ci.yml
├── .pre-commit-config.yaml
├── .editorconfig
├── .gitattributes                        # Git LFS
├── .gitignore
├── docker-compose.yml
└── README.md
```

### 3.3 Trois décisions structurantes

**D1 — Le crop du cou se fait en C#, jamais en Python.**
Le client détient déjà la série en mémoire. Transférer 500 coupes pour en garder 60 est
absurde. `POST /api/v1/detect-stenosis` reçoit **uniquement** les coupes cervicales.
Conséquence : `/api/detect-stenosis-center` est **supprimé**, et le path traversal
disparaît avec lui.

**D2 — NASCET/ECST et la recommandation vivent en Python.**
C'est là que sont les masques et les contours. Une seule implémentation, testée en
pytest, sans build .NET dans la boucle. Le C# n'affiche que ce que l'API lui renvoie.

**D3 — Le client C# est généré depuis `openapi.yaml`.**
`StenosisApiClient.cs` écrit à la main est supprimé. Un changement d'API qui casse le
client casse **la compilation**, pas la démo.

### 3.4 Mapping ancien → nouveau

| Fichier / dossier actuel | Destination | Action |
|---|---|---|
| `Visualisation-CrossPlateform/DeepBridge.Core/Models/` | `packages/dicom-core/src/Models/` | Migrer + `PatientAge`, `PatientBirthDate`, `PixelSpacing[2]` |
| `.../DeepBridge.Core/Services/DicomService.cs` | `packages/dicom-core/src/Reading/` | Migrer + gestion d'erreurs explicite |
| `.../DeepBridge.Core/Services/ImageService.cs` | `packages/dicom-core/src/Imaging/` | Migrer |
| `.../DeepBridge.Core/Services/NeckDetectionService.cs` | `packages/dicom-core/src/Neck/` | **Migrer + tests + seuils configurables** (O1) |
| `.../DeepBridge.Core/Services/WindowOptimisationService.cs` | `packages/dicom-core/src/Imaging/` | Migrer |
| `.../DeepBridge.Cross/ViewModels/` | `apps/desktop/src/ViewModels/` | Migrer, purger toute logique métier |
| `.../DeepBridge.Cross/Views/`, `*.axaml` | `apps/desktop/src/Views/` | Migrer |
| `.../DeepBridge.Cross/Utils/ImagesUtil.cs` | `apps/desktop/src/Rendering/` | Migrer |
| `Dicom/Dicom3D.cs` | `packages/dicom-core/src/Volume/` | **Découper** (542 l.) : volume ≠ rendu |
| `Dicom/DicomReader.cs`, `DicomImageProcessor.cs` | `packages/dicom-core/src/Reading/` | Fusionner dans `Reading/` |
| `API/StenosisApiClient.cs` | `apps/desktop/src/Services/` | **Remplacer par un client généré** |
| `StenoseDetection_U-Net/flask_api.py` | `services/ai-api/api/routes.py` | **Réécrire** — Flask → FastAPI, failles §2.2 |
| `flask_api.py::preprocess_image` | `services/ai-api/inference/preprocess.py` | Migrer |
| `flask_api.py::extract_carotid_areas` | `services/ai-api/inference/postprocess.py` | Migrer + sortie en **mm** |
| `flask_api.py::calculate_stenosis` | `services/ai-api/domain/stenosis.py` | **Jeter et réécrire** (O2) |
| `flask_api.py::load_unet_model` | `services/ai-api/inference/model.py` | Migrer |
| `flask_api.py::/api/detect-stenosis-center` | — | **Supprimer** (path traversal, cf. D1) |
| `config.ini` | `pyproject.toml` + variables d'env | Migrer, plus de chemin relatif |
| `requirements.txt`, `requirements_api.txt` | `services/ai-api/pyproject.toml` | Fusionner, **pinner** |
| `main.ipynb` | `services/ai-api/training/` | Isoler, sorties nettoyées |
| `carotide_detector_v2.h5` (2 copies) | `models/` | Dédupliquer, **Git LFS** |
| `StenoseDetection_U-Net/input/`, `result/` | hors dépôt | Retirer du versioning |
| `tpi-deepbridge-24-25-itu-groupe1/` (intégralité) | — | **Supprimer** |
| `Visualisation-CrossPlateform/DicomViewerForm*.cs` | — | **Supprimer** (WinForms mort) |
| `Visualisation-CrossPlateform/RenderDicomForm*.cs` | — | **Supprimer** — logique utile → `Rendering/` |
| `Visualisation-CrossPlateform/MainForm*.cs` | — | **Supprimer** |
| `Misc/DicomProcessor.cs`, `DicomProcessor2.cs` | — | **Supprimer** |
| `Utils/DoubleTrackBar.cs` | — | **Supprimer** (contrôle WinForms) |
| `Utils/CoreExtension.cs` | `packages/dicom-core/src/` | Trier : garder l'utile, jeter le reste |
| `*.bak`, `bin/`, `obj/`, `.vs/`, `.idea/` | — | **Supprimer + `.gitignore`** |
| `LANCER_PROJET_COMPLET.bat`, `START_API.*` | — | **Supprimer** → `docker compose up` |
| `test_api.py`, `test_endpoint_centre.py` | `services/ai-api/tests/` | Réécrire en pytest |

---

## 4. Flux de données

### 4.1 Vue d'ensemble

```
┌──────────────────────────────────────────────────────────────┐
│  apps/desktop  (C# / Avalonia)                               │
│                                                              │
│  1. Ouverture du dossier DICOM                               │
│  2. dicom-core : lecture, tri, validation de série           │
│  3. dicom-core : windowing → niveaux de gris                 │
│  4. dicom-core : détection du cou  ── O1 ──┐                 │
│  5. Extraction des coupes cervicales       │                 │
│  6. Encodage PNG → base64                  │                 │
└────────────────────────────────────────────┼─────────────────┘
                                             │
                     HTTP POST /api/v1/detect-stenosis
                     { slices[], pixel_spacing_mm,
                       slice_thickness_mm, patient }
                                             │
┌────────────────────────────────────────────▼─────────────────┐
│  services/ai-api  (Python / FastAPI)                         │
│                                                              │
│  7.  Validation Pydantic (taille, nombre, format)            │
│  8.  inference/preprocess  : CLAHE, resize 256×256           │
│  9.  inference/model       : U-Net → masque binaire          │
│  10. inference/postprocess : contours → diamètres en mm      │
│  11. domain/stenosis       : NASCET + ECST      ── O2 ──     │
│  12. domain/recommendation : rules.yaml         ── O3 ──     │
└────────────────────────────────────────────┬─────────────────┘
                                             │
                     200  { stenosis: { left, right },
                            recommendation, masks[], warnings[] }
                                             │
┌────────────────────────────────────────────▼─────────────────┐
│  apps/desktop                                                │
│  13. Superposition des masques sur les coupes                │
│  14. Affichage NASCET / ECST + recommandation + rule_id      │
│  15. Mention « aide à la décision — validation médicale »    │
└──────────────────────────────────────────────────────────────┘
```

### 4.2 Frontière C# / Python

| Responsabilité | Côté | Justification |
|---|---|---|
| Lecture DICOM, tri, validation | **C#** | Le client détient le dossier patient |
| Windowing, niveaux de gris | **C#** | Nécessaire à l'affichage de toute façon |
| Détection du cou (O1) | **C#** | Évite de transférer la série entière (D1) |
| Reconstruction 3D, rendu | **C#** | OpenGL/OpenTK, temps réel |
| Segmentation U-Net | **Python** | TensorFlow |
| Diamètres, NASCET/ECST (O2) | **Python** | Là où sont les masques (D2) |
| Recommandation (O3) | **Python** | Règles pures, testables sans build .NET (D2) |
| Persistance patient | **aucun des deux** | Hors périmètre V2 — pas de base de données |

### 4.3 Contrat HTTP

`packages/contracts/openapi.yaml` est **la** source de vérité.
Le client C# en est généré (NSwag). Les schémas Pydantic doivent lui correspondre.
Un changement de contrat non répercuté fait échouer la CI.

**Endpoints V1**

| Méthode | Route | Rôle |
|---|---|---|
| `GET` | `/api/v1/health` | Vivacité + modèle chargé + version |
| `POST` | `/api/v1/detect-stenosis` | Coupes cervicales → masques + NASCET/ECST + recommandation |

Deux endpoints. Pas plus tant qu'un besoin réel n'est pas démontré.

**Requête**

```json
{
  "slices": ["<png base64>", "..."],
  "pixel_spacing_mm": [0.488, 0.488],
  "slice_thickness_mm": 1.0,
  "patient": { "age": 68, "sex": "M", "symptomatic": true }
}
```

**Réponse**

```json
{
  "stenosis": {
    "left":  { "nascet_percent": 72.4, "ecst_percent": 85.1, "confidence": 0.88 },
    "right": { "nascet_percent": 12.0, "ecst_percent": 31.5, "confidence": 0.91 }
  },
  "recommendation": {
    "text": "Revascularisation à envisager — avis chirurgical",
    "rule_id": "R-070-SYMPT",
    "rules_version": "1.0.0"
  },
  "masks": ["<png base64>", "..."],
  "slices_processed": 58,
  "warnings": [],
  "disclaimer": "Aide à la décision. Ne constitue pas un diagnostic."
}
```

**Erreurs.** Un seul format, jamais de `str(exception)` renvoyé au client.

```json
{ "error": { "code": "MISSING_PIXEL_SPACING",
             "message": "PixelSpacing absent : mesure en mm impossible" } }
```

**Règles de contrat, non négociables :**

- `pixel_spacing_mm` est **obligatoire**. Absent ⇒ `422`, jamais de repli sur les pixels.
- Tout pourcentage est nommé (`nascet_` / `ecst_`). Jamais de `stenosis_percent` nu.
- Un calcul impossible produit une **erreur**, jamais `0.0`.
- `warnings[]` remonte les dégradations non bloquantes (coupes ignorées, confiance basse).
- Toute rupture de compatibilité ⇒ nouvelle version d'URL + entrée dans `contracts/CHANGELOG.md`.

### 4.4 Contraintes de sécurité du service

| Point | Règle |
|---|---|
| Aucun chemin serveur exposé | Le client n'envoie **que** des images. Jamais de chemin. |
| CORS | Origines explicites en configuration. Jamais `*`. |
| Taille de requête | Plafond en octets **et** en nombre de coupes. |
| Mode debug | `debug` **jamais** activé hors machine locale. Serveur ASGI de production. |
| Erreurs | Message générique au client, stack complète dans les logs serveur. |
| Logs | **Aucune donnée identifiante patient** (nom, ID, date de naissance). |
| Secrets | Variables d'environnement. `gitleaks` en pre-commit. |

---

## 5. Règles de contribution

### 5.1 Outillage

| Domaine | Outil | Rôle |
|---|---|---|
| Python — lint + format | **Ruff** | Remplace black, isort, flake8, pyupgrade |
| Python — types | **mypy** (`strict` sur `domain/`) | Les règles cliniques ne tolèrent pas un `None` surprise |
| Python — tests | **pytest** + `pytest-cov` | — |
| Python — dépendances | **uv** + `pyproject.toml` **pinné** | Builds reproductibles |
| C# — format | **`.editorconfig`** + `dotnet format` | Natif, rien à installer |
| C# — qualité | Analyzers Roslyn + `TreatWarningsAsErrors` | Un warning ignoré est permanent |
| C# — tests | **xUnit** | — |
| C# — client API | **NSwag** depuis `openapi.yaml` | Fin du client écrit à la main |
| Hooks Git | **pre-commit** | Un seul outil pour les deux langages |
| Secrets | **gitleaks** (via pre-commit) | — |
| Conteneur | **Docker** + `docker-compose` | API uniquement |
| CI | **GitHub Actions** | — |
| Gros fichiers | **Git LFS** | `models/*.h5` |

**Outils écartés, et pourquoi.**

- **Husky : non.** Il impose Node/npm dans un dépôt C# + Python qui n'en a aucun besoin.
  `pre-commit` couvre les deux langages avec un seul fichier YAML.
- **SonarQube auto-hébergé : non.** Un serveur à maintenir pour 3 développeurs est
  disproportionné. **Si le dépôt GitHub est public, activer SonarCloud** (gratuit,
  ~10 lignes de CI). Sinon, Ruff + analyzers Roslyn couvrent l'essentiel sans maintenance.

### 5.2 Standards de code

**Transversal**

- Nommage explicite. `DicomProcessor2` et `Misc/` sont l'anti-exemple à ne jamais reproduire.
- Un fichier > 400 lignes ⇒ justification en revue, ou découpage.
- Une fonction > 50 lignes ⇒ découpage.
- Aucun secret, aucun chemin absolu, aucune donnée patient dans le code ou les logs.
- Erreurs explicites. `except Exception: pass` et `catch { }` sont refusés en revue.
- Pas de fichier `.bak` : c'est à ça que sert Git.
- Toute constante clinique (seuil, pourcentage) est nommée et documentée. Aucun nombre magique.

**Python**

- Ruff avec la configuration du dépôt, aucune exception locale sans commentaire justificatif.
- Annotations de type sur toute fonction publique. `domain/` en mypy strict.
- `domain/` n'importe **ni** FastAPI, **ni** TensorFlow, **ni** `os.path`. Fonctions pures.
- Docstrings sur tout ce qui touche au calcul clinique, avec la référence de la méthode.

**C#**

- `Nullable` activé sur tous les projets. `TreatWarningsAsErrors` en Release.
- `dicom-core` ne référence **aucun** paquet UI (Avalonia, WinForms, System.Drawing).
- Les ViewModels orchestrent, ils ne calculent pas.
- `async`/`await` de bout en bout, jamais de `.Result` ni de `.Wait()`.

**Tests — exigence minimale**

| Zone | Exigence |
|---|---|
| `domain/stenosis.py` (O2) | Tests exhaustifs, cas limites inclus : division par zéro, `PixelSpacing` absent, masque vide |
| `domain/recommendation.py` (O3) | Une assertion par règle de `rules.yaml` + cas « aucune règle » |
| `dicom-core/Neck/` (O1) | Tests sur séries réelles anonymisées |
| `dicom-core/Reading/` | Tests sur DICOM malformés |
| UI | Non requis |

Une PR qui touche `domain/` sans test est refusée.

### 5.3 Git

**Branches** — `main` protégée, aucun push direct.
`feat/<sujet>`, `fix/<sujet>`, `refactor/<sujet>`, `docs/<sujet>`.

**Commits** — Conventional Commits.

```
feat(stenosis): calcul NASCET et ECST en millimètres
fix(api): rejeter les requêtes sans pixel_spacing
refactor(dicom-core): extraire la reconstruction volumique de Dicom3D
```

**Pull requests**

- 1 approbation minimum. Aucun auto-merge.
- CI verte obligatoire.
- Périmètre unique : une PR qui refactore *et* ajoute une fonctionnalité est renvoyée.
- Le template rappelle : contrat OpenAPI à jour ? tests ajoutés ? secret ou donnée patient introduit ?

**Hooks pre-commit** — bloquants : Ruff (lint + format), `dotnet format --verify-no-changes`,
gitleaks, fin de fichier / espaces en fin de ligne, blocage des gros fichiers hors LFS.

### 5.4 CI

Deux jobs, déclenchés sur PR vers `main`.

| Job | Étapes |
|---|---|
| `python` | `uv sync` → `ruff check` → `ruff format --check` → `mypy` → `pytest --cov` → build Docker |
| `dotnet` | `dotnet restore` → `dotnet format --verify-no-changes` → `dotnet build -warnaserror` → `dotnet test` |

Un job rouge bloque le merge. Aucun contournement.

### 5.5 Démarrage local

```bash
# Service IA
docker compose up ai-api          # http://localhost:8000/docs

# Client desktop
dotnet run --project apps/desktop
```

Aucun script `.bat`. Aucune étape manuelle.

---

## 6. Migration

Ordre imposé — chaque phase suppose la précédente terminée.

| Phase | Contenu | Sortie attendue |
|---|---|---|
| **0 — Assainissement** | `.gitignore` complet, purge `bin/obj/.vs/.idea/*.bak`, Git LFS sur `models/`, déduplication du `.h5` | Dépôt propre, historique allégé |
| **1 — Sécurité** | Fermer les 5 failles du §2.2, y compris la suppression de `/detect-stenosis-center` | API non exploitable à distance |
| **2 — Outillage** | `.editorconfig`, Ruff, pre-commit, CI, Dockerfile | Toute PR est vérifiée automatiquement |
| **3 — Squelette** | Créer l'arborescence, migrer `DeepBridge.Core` → `dicom-core`, supprimer les deux projets WinForms | Un seul projet C# compile |
| **4 — Contrat** | Rédiger `openapi.yaml`, réécrire le service en FastAPI, générer le client C# | Client et serveur synchronisés par construction |
| **5 — O1** | Durcir la détection du cou, seuils configurables, tests sur séries réelles | Crop fiable côté client |
| **6 — O2** | Écrire `domain/stenosis.py` — NASCET + ECST en mm | Pourcentages cliniquement nommés |
| **7 — O3** | `rules.yaml` + moteur, lecture de `PatientAge` / `PatientBirthDate` | Recommandation tracée par `rule_id` |

**Ne pas commencer la phase 5 avant que les phases 0 à 4 soient terminées.**
Construire les objectifs cliniques sur la base actuelle reviendrait à reproduire
exactement la situation dont ce document part.

---

## 7. Avertissement

DeepBridge est un projet académique. Il n'est ni certifié dispositif médical, ni validé
cliniquement, et ne doit pas être utilisé pour une décision thérapeutique réelle.
Les seuils et règles présentés dans ce document sont des hypothèses de travail
destinées à être revues par un référent médical.
