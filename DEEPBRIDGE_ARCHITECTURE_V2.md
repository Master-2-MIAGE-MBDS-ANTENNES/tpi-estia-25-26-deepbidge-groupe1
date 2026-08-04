# DeepBridge — Historique de la refonte (Architecture V2)

> **Ce document est une trace historique**, pas une spec vivante. Il raconte l'audit du
> code hérité, les décisions prises et ce qui a été livré pendant la refonte (phases 0-4,
> 2026-07 à 2026-08). Pour l'état actuel du dépôt et comment le lancer : `README.md`. Pour
> les règles d'équipe en vigueur (outillage, standards, Git, CI) : `README.md`. Pour
> le travail clinique restant (O1/O2/O3) : les [issues GitHub](../../issues) du dépôt.

**Équipe :** 3 ingénieurs — Master 2 MBDS. **A remplacé :**
`tpi-deepbridge-24-25-itu-groupe1/`, `Visualisation-CrossPlateform/`, `StenoseDetection_U-Net/`
(WinForms x2 + Flask, supprimés phases 3-4, accessibles via le tag Git `legacy-pre-refactor`).

---

## 0. Cadrage d'exécution (2026-07-30)

**Échéance.** Soutenance/rendu dans un mois, ~2026-08-30. Le plan complet (8 phases,
réécriture FastAPI, client généré NSwag, CI, Docker, Git LFS complet) ne pouvait pas être
bouclé et validé sereinement dans ce délai avec 3 personnes qui devaient aussi produire le
rapport et préparer la soutenance.

**Portée retenue :** phases 0 à 4 (assainissement, sécurité de l'API Flask,
outillage/CI, squelette monorepo, contrat OpenAPI). Les objectifs cliniques O1/O2/O3
(durcissement de la détection du cou, NASCET/ECST, moteur de recommandation) ont été
laissés en roadmap et sont désormais suivis comme issues GitHub plutôt que dans ce
document — ils n'ont pas été commencés pendant cette itération, ce qui n'est pas une
régression (aucune version validée de ces objectifs n'a jamais existé).

**Sauvegarde avant suppression.** Avant toute suppression des projets legacy (WinForms x2),
un tag Git annoté `legacy-pre-refactor` a été posé sur `main` — il capture l'état complet du
dépôt avant la refonte (les deux projets WinForms, la version d'origine de
`StenoseDetection_U-Net/`) et sert de point de référence pour le rapport et la soutenance.

**Target framework .NET.** Tous les projets C# sont restés sur **.NET 8** pour cette
itération, pour ne pas casser la cohérence des `.csproj` (`TargetFramework`,
`TreatWarningsAsErrors` en Release) ni exposer à des incompatibilités de packages
(EvilDICOM, Avalonia 11.3.8) non testées.

### État d'avancement final

| Phase | Statut |
|---|---|
| 0 — Assainissement | Fait |
| 1 — Sécurité API Flask | Fait |
| 2 — Outillage | Fait (Ruff/mypy/pytest, xUnit, .editorconfig, pre-commit, CI) |
| 3 — Squelette monorepo | Fait : `apps/desktop` (`DeepBridge.Desktop`) et `packages/dicom-core` (`DeepBridge.DicomCore`) créés, code migré et renommé (`DicomSeriesReader`, `DicomWindowRenderer`, `WindowingPresetService`, `WindowingPreset`, `AvaloniaBitmapConverter`), les deux projets WinForms legacy supprimés. Vue 3D reconstruite (cf. audit ci-dessous) : `packages/dicom-core/src/Volume/` + `apps/desktop/src/Rendering/Volume3DControl.cs`. |
| 4 — Contrat API | Fait (cf. audit ci-dessous) : `packages/contracts/openapi.yaml` + `CHANGELOG.md`, service réécrit en FastAPI dans `services/ai-api/`, client C# généré par NSwag (`apps/desktop/src/Services/StenosisApiClient.Generated.cs`). `StenoseDetection_U-Net/` supprimé. |
| 5-7 — O1/O2/O3 | Non commencés — suivis en issues GitHub |

### Audit du 2026-08-03 — correction de la Phase 3

En reprenant le travail à l'étape 3, deux écarts ont été trouvés entre ce que la Phase 3
annonçait « Fait » et ce que le commit `3f85fad` avait réellement livré : la suppression des
WinForms avait emporté plus que prévu.

1. **Vue 3D perdue, puis reconstruite.** `Dicom3D.cs` (542 lignes, nuage de points + rendu
   OpenGL) était utilisé uniquement par `RenderDicomForm.cs`, un formulaire **WinForms**
   racine de `Visualisation-CrossPlateform/` — un point d'entrée distinct de l'app Avalonia,
   qui n'avait **jamais** exposé la 3D avant ce refactor (`MainWindow.axaml.cs` n'ouvrait que
   la vue 2D). La suppression du WinForms legacy en Phase 3 avait donc supprimé `Dicom3D.cs`
   sans le migrer — pas une régression du produit livré jusque-là, mais un écart entre le
   plan et l'exécution. Décision (arbitrage utilisateur) : la reconstruire plutôt que la
   descoper. Fait :
   - `packages/dicom-core/src/Volume/VolumePointCloudBuilder.cs` — reconstruction volumique
     pure (aucune dépendance GL ni `System.Drawing`, réutilise `DicomWindowRenderer` pour le
     fenêtrage), testée en xUnit (6 tests, cas limites : slices vides, threshold, bornes hors
     plage).
   - `apps/desktop/src/Rendering/Volume3DControl.cs` — rendu sur `OpenGlControlBase`
     (`Avalonia.OpenGL`, déjà inclus dans le paquet `Avalonia` de base) au lieu de
     `OpenTK.GLControl` (WinForms-only). Caméra orbitale à la souris (glisser = rotation,
     molette = zoom) au lieu de la caméra WASD + plans de coupe de l'original.
   - Bouton « 3D Render » de `DicomViewer.axaml` (présent mais non câblé avant cet audit)
     relié à `Volume3DWindow`, qui construit le nuage de points sur la plage de coupes
     courante (cadrage cervical si « Localiser le cou » a déjà été lancé).
   - **Volontairement laissé de côté** par rapport à l'original (`RenderDicomForm.cs`, 1259
     lignes) : extraction de coupe oblique avec aperçu, sliders de plan de coupe
     avant/arrière, sauvegarde de coupe sur disque. À rouvrir seulement si un besoin réel
     apparaît.
   - **Non vérifié visuellement à l'époque** : compilation propre, 19/19 tests xUnit,
     lancement de l'app sans crash confirmés dans la session, mais le rendu GL réel
     (rotation/zoom à la souris sur un vrai dossier DICOM) n'avait pas pu être vérifié faute
     d'environnement graphique interactif. **À valider manuellement par l'équipe avant la
     soutenance si ce n'est pas déjà fait.**
2. **`PixelSpacing[2]` / `PatientAge` / `PatientBirthDate` toujours pas lus.** Assigné à la
   Phase 3 par le plan d'origine, mais le commit `3f85fad` avait renommé/déplacé sans changer
   le modèle. Non bloquant à l'époque (ces champs ne sont nécessaires qu'aux objectifs
   cliniques O2/O3) — reste une dépendance technique documentée dans les issues
   correspondantes.

### Phase 4 — contrat API (2026-08-03)

`StenoseDetection_U-Net/` (Flask) a été réécrit en FastAPI dans `services/ai-api/`, avec
`packages/contracts/openapi.yaml` comme source de vérité du transport HTTP et un client C#
généré par NSwag (plus de `StenosisApiClient.cs` écrit à la main).

- **Décision d'arbitrage utilisateur (2026-08-03) : le calcul de sténose reste l'heuristique
  en pixels, pas NASCET/ECST.** Une version antérieure de ce document décrivait un contrat
  cible avec `nascet_percent`/`ecst_percent` — ce champ dépend de l'objectif O2, non
  implémenté à ce stade. Plutôt que d'anticiper O2 hors de son phasage, ou de publier un
  contrat qui nomme `nascet_percent` un calcul qui n'en est pas un, le contrat V1 expose
  honnêtement l'heuristique existante sous `stenosis_{left,right}_heuristic_percent` avec
  `method: "pixel_area_ratio_v1"`. Documenté dans `packages/contracts/CHANGELOG.md` : le jour
  où O2 est fait, `nascet_percent`/`ecst_percent` sont une rupture de compatibilité
  versionnée, pas un renommage silencieux du même champ.
- **`/api/process-single` abandonné, pas migré.** Aucun consommateur (`apps/desktop`
  n'appelait encore aucun endpoint). Cohérent avec le contrat cible : deux endpoints, pas
  plus tant qu'un besoin réel n'est pas démontré. L'upload multipart (`decode_file_image`)
  a disparu avec lui : seul le JSON base64 reste.
- **Restructuration `services/ai-api/`.** `stenosis_api/app.py` → `api/main.py` (assemblage
  FastAPI, middlewares, gestion d'erreurs) + `api/routes.py` (endpoints) + `api/schemas.py`.
  `calculate_stenosis` → `domain/stenosis_heuristic.py` : fonction pure (zéro IO). Nommée
  `stenosis_heuristic.py`, pas `stenosis.py`, pour ne pas entrer en collision avec le futur
  fichier NASCET/ECST (O2). `preprocess_image`/`decode_base64_image` →
  `inference/preprocess.py`, `extract_carotid_areas`/`encode_mask_png_base64` →
  `inference/postprocess.py`, chargement du modèle inchangé dans `inference/model.py`.
  `config.ini` → `settings.py` (Pydantic `BaseSettings`, variables d'environnement
  préfixées `AI_API_`, plus de chemin relatif).
- **`carotide_detector_v2.h5` déplacé vers `models/`**, suivi par Git LFS.
- **`main.ipynb` → `services/ai-api/training/train_unet.ipynb`**, sorties de cellules
  nettoyées. `StenoseDetection_U-Net/input/`, `result/` (échantillons de démo/dev, ~11 Mo)
  retirés du dépôt, sauf une image conservée comme fixture de test
  (`services/ai-api/tests/fixtures/sample_slice.png`).
- **`StenoseDetection_U-Net/` supprimé en intégralité** une fois la migration terminée —
  état d'origine toujours accessible via le tag `legacy-pre-refactor`.
- **Outillage : Poetry, pas `uv`.** Exigence explicite de l'utilisateur, formulée en
  Phase 1.
- **Vérifié dans cette session :** `poetry run pytest` (31 tests), `ruff check`/`format`,
  `mypy` tous verts dans `services/ai-api/` ; `dotnet build`/`dotnet format
  --verify-no-changes`/`dotnet test` verts sur `DeepBridge.slnx` avec le client généré
  inclus. La Phase 4 avait aussi produit un `Dockerfile`/`docker-compose.yml`, jamais buildés
  faute de démon Docker dans la session ; **retirés le 2026-08-04** (décision d'arbitrage
  utilisateur) faute de valeur ajoutée démontrée pour une équipe de 3 qui lance tout en local
  via Poetry/dotnet — à réintroduire si un besoin réel de conteneurisation (déploiement,
  onboarding) apparaît.

### Nettoyage architecture C# (2026-08-04, hors numérotation de phase)

Un audit du code des phases 0-4 a montré que le découpage en dossiers avait l'air propre
mais que les Views Avalonia (`.axaml.cs`) appelaient directement les services métier de
`packages/dicom-core`, court-circuitant systématiquement la couche ViewModel — plus un
ViewModel mort et dupliqué, un `Model` faisant de l'I/O, et ~250 lignes de boilerplate
`INotifyPropertyChanged` répétées à la main. Corrigé :

- Adoption de **CommunityToolkit.Mvvm** (`ObservableObject`/`[ObservableProperty]`/
  `[RelayCommand]`) dans `apps/desktop` : élimine le boilerplate et la classe `RelayCommand`
  faite main qui vivait, sans rapport, dans `NeckDetectionDialogViewModel.cs`.
- Les 4 fenêtres (`MainWindow`, `DicomViewer`, `NeckDetectionDialog`, `Volume3DWindow`) ont
  chacune un ViewModel qui possède l'état et appelle les services dicom-core
  (`NeckDetectionService`, `VolumePointCloudBuilder`, `DicomSeriesReader`,
  `WindowingPresetService`) ; le code-behind ne fait plus que relayer les événements UI et
  synchroniser l'affichage. `NeckDetectionDialogViewModel`, jusque-là mort et dupliqué, est
  désormais le seul endroit qui déclenche la détection du cou.
- `packages/dicom-core` : extraction du parsing DICOM de `DicomMetadata` (Model) vers
  `Reading/DicomMetadataMapper.cs` (le Model redevient une DTO pure) ; nouvelle
  `DicomSeriesReader.ListDicomFolders` (reprend le scan de dossiers qui vivait dans
  `MainWindow.axaml.cs`) ; nouvelle `WindowingOption` (remplace les sentinelles de chaîne
  français/anglais comparées par égalité de texte pour le choix de fenêtrage).
- Deux bugs corrigés en passant (découverts en touchant ce code, hors périmètre initial de
  l'audit) : `DicomSeriesReader.ReadAllDicomFiles` excluait la première coupe de chaque
  série du résultat (`Skip(1)` après lecture de la coupe 0 pour validation uniquement) ; le
  bouton Annuler de la détection du cou ne annulait en réalité rien (`CancellationToken`
  créé mais jamais transmis à `NeckDetectionService.DetectNeckAsync`, maintenant un
  paramètre réel du service). Un troisième, plus mineur (affichage) : « Patient Sexe »
  affichait `PatientName` par copier-coller, corrigé dans `MainWindow`/`DicomViewer`.
- Nouveau projet de tests `apps/desktop/tests/DeepBridge.Desktop.Tests.csproj` (xUnit) : les
  ViewModels possédant maintenant la logique d'orchestration, ils sont testables sans UI.
- **Vérifié :** `dotnet build`/`dotnet format --verify-no-changes`/`dotnet test` verts (33
  tests au total), `pre-commit run --all-files` vert. **Non vérifié :** rendu GL, sliders et
  dialogues n'avaient pas été testés visuellement dans cette session (pas d'environnement
  graphique disponible) — à valider manuellement par l'équipe si ce n'est pas déjà fait.
- Hors périmètre (décision explicite) : réécriture en bindings XAML deux-voies des 3
  fenêtres sans binding existant (`DicomViewer`, `NeckDetectionDialog`, `Volume3DWindow`) ;
  câblage du client API généré (`StenosisApiClient.Generated.cs`, toujours non utilisé) —
  laissé pour les issues O1/O2/O3.

---

## 1. Résumé métier (au moment de la refonte)

DeepBridge est une application d'aide au diagnostic des sténoses carotidiennes. Le
praticien ouvre un dossier patient DICOM, l'application visualise la série en 2D et 3D,
isole la région du cou, segmente les carotides par réseau de neurones, et — à terme —
quantifie le degré d'obstruction et propose une conduite à tenir. Description à jour et
état actuel : `README.md`.

**Objectifs de base (déjà couverts par les phases 0-4) :**

| # | Objectif | État à la fin de la refonte |
|---|---|---|
| B1 | Lecture et visualisation fluide des séries DICOM 2D/3D | Fait — dédupliqué en un seul projet Avalonia |
| B2 | Segmentation des carotides par U-Net | Fait — API sécurisée (Phase 1), réécrite en FastAPI (Phase 4) |

**Objectifs cliniques (non commencés pendant cette refonte, suivis en issues GitHub) :**

| # | Objectif | Issue |
|---|---|---|
| O1 | Isolation algorithmique de la région cervicale (crop), côté client | Voir issues GitHub du dépôt |
| O2 | Calcul du degré de sténose en NASCET/ECST (mm, via `PixelSpacing`), remplaçant l'heuristique pixels actuelle | Voir issues GitHub du dépôt |
| O3 | Recommandation patient (table de règles versionnée, âge/sexe/symptomatique) | Voir issues GitHub du dépôt |

---

## 2. Audit de l'existant (avant refonte)

### 2.1 Ce qui existait

| Dossier | Contenu | Verdict |
|---|---|---|
| `tpi-deepbridge-24-25-itu-groupe1/` | WinForms .NET 8 + copie de l'IA | Supprimé |
| `Visualisation-CrossPlateform/` | Avalonia + `DeepBridge.Core` + WinForms legacy | Extrait puis supprimé |
| `StenoseDetection_U-Net/` | Flask + `.h5` + notebook | Réécrit |

### 2.2 Défauts majeurs constatés

**Duplication.** `RenderDicomForm.cs`, `Dicom3D.cs`, `DicomReader.cs`, `DicomProcessor.cs`,
`CoreExtension.cs` étaient identiques à la ligne près entre les deux projets C#.
`DicomViewerForm.cs` avait divergé de 365 lignes : fork silencieux, les deux versions
étaient « vivantes », personne ne savait laquelle faisait foi. Le modèle
`carotide_detector_v2.h5` (23 Mo) était présent deux fois.

**Hygiène Git.** 91 fichiers `bin/`, `obj/`, `.vs/`, `.idea/` versionnés. `.gitignore`
racine = 7 lignes couvrant macOS et Jupyter, aucune règle .NET ou Python.
`DicomViewerForm_BACKUP.cs.bak` et `_BACKUP_AUTO.cs.bak` committés — versioning manuel par
copie de fichier, dans un dépôt Git. `.git` pesait 43 Mo.

**Structure.** `DicomViewerForm.cs` (1331 lignes) et `RenderDicomForm.cs` (1259 lignes)
mélangeaient UI, parsing DICOM, rendu OpenGL et appels HTTP dans un seul fichier. Un
dossier nommé `Misc/` contenait `DicomProcessor.cs` **et** `DicomProcessor2.cs`. La
solution Avalonia référençait 3 projets dont le WinForms legacy : l'entrypoint réel était
indéterminable.

**Sécurité — failles fermées en Phase 1.**

| Faille | Emplacement | Impact |
|---|---|---|
| `debug=True` + `host='0.0.0.0'` | `flask_api.py:401` | Console Werkzeug exposée → RCE |
| `dicom_folder` fourni par le client, lu sur le serveur | `flask_api.py:302` | Path traversal, lecture arbitraire du FS |
| `CORS(app)` sans origine | `flask_api.py:20` | Toute page web pouvait appeler l'API |
| `except Exception as e: jsonify(str(e))` | partout | Fuite de chemins et de stack traces |
| Aucune limite de taille d'upload | tous les endpoints | Épuisement mémoire trivial |

**Dépendances.** `requirements.txt` = 4 lignes non pinnées, sans `flask`, `flask-cors`,
`pydicom` ni `pillow` : l'API ne démarrait pas avec ce fichier. Un second
`requirements_api.txt` existait ailleurs — deux sources de vérité.

**Logique métier dispersée.** La détection du cou existait en C# (`NeckDetectionService`,
heuristique du ratio de vide) **et** en Python (`center_slice ± 30` codé en dur). Deux
implémentations incohérentes de la même règle.

**Modèle.** `DicomMetadata` chargeait l'intégralité des `PixelData` en `List<byte>` pour
chaque coupe : la série complète résidait en RAM. `PixelSpacing` ne conservait que sa
première composante. `PatientAge` et `PatientBirthDate` n'étaient pas lus.

**Absent.** Aucun test automatisé, aucune CI, aucun Dockerfile, aucun linter, aucun
formateur, aucun `.editorconfig`. `main.ipynb` était versionné avec ses sorties et
constituait la seule trace de l'entraînement.

---

## 3. Décisions structurantes prises pendant la refonte

**D1 — Le crop du cou se fait en C#, jamais en Python.** Le client détient déjà la série en
mémoire. Transférer 500 coupes pour en garder 60 est absurde. `POST /api/v1/detect-stenosis`
ne reçoit que des coupes déjà cadrées côté client. Conséquence : l'ancien endpoint
`/api/detect-stenosis-center` (path traversal) a été supprimé plutôt que migré.

**D2 — NASCET/ECST et la recommandation vivront en Python (quand O2/O3 seront faits).**
C'est là que sont les masques et les contours. Une seule implémentation, testée en pytest,
sans build .NET dans la boucle. Le C# n'affichera que ce que l'API lui renvoie.

**D3 — Le client C# est généré depuis `openapi.yaml`.** `StenosisApiClient.cs` écrit à la
main a été supprimé. Un changement d'API qui casse le client casse la compilation, pas la
démo.

---

## 4. Mapping ancien → nouveau

| Fichier / dossier d'origine | Destination | Résultat |
|---|---|---|
| `Visualisation-CrossPlateform/DeepBridge.Core/Models/` | `packages/dicom-core/src/Models/` | Migré (Phase 3) — `PatientAge`, `PatientBirthDate`, `PixelSpacing[2]` non repris, dépendance connue des objectifs O2/O3 |
| `.../DeepBridge.Core/Services/DicomService.cs` | `packages/dicom-core/src/Reading/` | Migré + gestion d'erreurs explicite |
| `.../DeepBridge.Core/Services/ImageService.cs` | `packages/dicom-core/src/Imaging/` | Migré |
| `.../DeepBridge.Core/Services/NeckDetectionService.cs` | `packages/dicom-core/src/Neck/` | Migré + tests. Seuils configurables : reste à faire (O1) |
| `.../DeepBridge.Core/Services/WindowOptimisationService.cs` | `packages/dicom-core/src/Imaging/` | Migré |
| `.../DeepBridge.Cross/ViewModels/` | `apps/desktop/src/ViewModels/` | Migré, logique métier purgée (nettoyage 2026-08-04) |
| `.../DeepBridge.Cross/Views/`, `*.axaml` | `apps/desktop/src/Views/` | Migré |
| `.../DeepBridge.Cross/Utils/ImagesUtil.cs` | `apps/desktop/src/Rendering/` | Migré |
| `Dicom/Dicom3D.cs` | `packages/dicom-core/src/Volume/` + `apps/desktop/src/Rendering/` | Reconstruit (audit 2026-08-03, hors WinForms `RenderDicomForm.cs` d'origine) : volume (`VolumePointCloudBuilder`, pur) ≠ rendu (`Volume3DControl`, `OpenGlControlBase`) |
| `Dicom/DicomReader.cs`, `DicomImageProcessor.cs` | `packages/dicom-core/src/Reading/` | Fusionné |
| `API/StenosisApiClient.cs` | `apps/desktop/src/Services/StenosisApiClient.Generated.cs` | Remplacé (Phase 4) — généré par NSwag depuis `packages/contracts/openapi.yaml` |
| `StenoseDetection_U-Net/flask_api.py` | `services/ai-api/api/main.py` + `api/routes.py` | Réécrit (Phase 4) — Flask → FastAPI, failles §2.2 déjà closes en Phase 1 |
| `stenosis_api/processing.py::preprocess_image`, `decode_base64_image` | `services/ai-api/inference/preprocess.py` | Migré |
| `stenosis_api/processing.py::extract_carotid_areas`, `encode_mask_png_base64` | `services/ai-api/inference/postprocess.py` | Migré — reste en pixels, pas en mm (O2 non fait) |
| `stenosis_api/processing.py::calculate_stenosis` | `services/ai-api/domain/stenosis_heuristic.py` | Migré, pas réécrit — heuristique pixels conservée telle quelle, renommée honnêtement. `domain/stenosis.py` (NASCET/ECST) reste à écrire pour O2 |
| `stenosis_api/model.py::load_unet_model` | `services/ai-api/inference/model.py` | Migré |
| `flask_api.py::/api/process-single` | — | Abandonné (pas migré — aucun consommateur) |
| `flask_api.py::/api/detect-stenosis-center` | — | Supprimé en Phase 1 (path traversal, cf. D1) |
| `config.ini` (via `stenosis_api/settings.py`) | `services/ai-api/settings.py` | Migré — Pydantic `BaseSettings`, variables d'env `AI_API_*` |
| `requirements.txt`, `requirements_api.txt` | `services/ai-api/pyproject.toml` | Fusionné en Poetry (Phase 1) |
| `main.ipynb` | `services/ai-api/training/train_unet.ipynb` | Migré — sorties de cellules nettoyées |
| `carotide_detector_v2.h5` | `models/carotide_detector_v2.h5` | Migré — Git LFS |
| `StenoseDetection_U-Net/input/`, `result/` | hors dépôt (sauf `services/ai-api/tests/fixtures/sample_slice.png`) | Retiré |
| `tpi-deepbridge-24-25-itu-groupe1/` (intégralité) | — | Supprimé |
| `Visualisation-CrossPlateform/DicomViewerForm*.cs`, `RenderDicomForm*.cs`, `MainForm*.cs` | — | Supprimé (WinForms mort) |
| `Misc/DicomProcessor.cs`, `DicomProcessor2.cs` | — | Supprimé |
| `Utils/DoubleTrackBar.cs` | — | Supprimé (contrôle WinForms) |
| `*.bak`, `bin/`, `obj/`, `.vs/`, `.idea/` | — | Supprimé + `.gitignore` |
| `LANCER_PROJET_COMPLET.bat`, `START_API.*` | — | Supprimé → commandes documentées dans `README.md` (`poetry run uvicorn`, `dotnet run`) |
| `test_api.py`, `test_endpoint_centre.py` | `services/ai-api/tests/` | Réécrit en pytest |

---

## 5. Frontière C# / Python retenue

| Responsabilité | Côté | Justification |
|---|---|---|
| Lecture DICOM, tri, validation | C# | Le client détient le dossier patient |
| Windowing, niveaux de gris | C# | Nécessaire à l'affichage de toute façon |
| Détection du cou (O1) | C# | Évite de transférer la série entière (D1) |
| Reconstruction 3D, rendu | C# | OpenGL, temps réel |
| Segmentation U-Net | Python | TensorFlow |
| Diamètres, NASCET/ECST (O2) | Python | Là où sont les masques (D2) |
| Recommandation (O3) | Python | Règles pures, testables sans build .NET (D2) |
| Persistance patient | Aucun des deux | Hors périmètre — pas de base de données |

Contrat HTTP actuel, règles de contrat en vigueur et sécurité du service : voir
`README.md`. Historique des ruptures de compatibilité : `packages/contracts/CHANGELOG.md`.

---

## 6. Avertissement

DeepBridge est un projet académique. Il n'est ni certifié dispositif médical, ni validé
cliniquement. Voir `README.md` pour l'avertissement complet.
