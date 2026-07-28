# DeepBridge — Vue d'ensemble et démarrage rapide

Ce document décrit l'état actuel des trois projets présents dans le dépôt. Il n'impose aucune modification aux travaux hérités.

> DeepBridge est un prototype académique d'aide à l'analyse. Il ne constitue pas un dispositif médical et ne produit pas de diagnostic.

## Vue d'ensemble

| Dossier | Rôle | Technologie | État |
|---|---|---|---|
| `StenoseDetection_U-Net/` | Segmentation des carotides et estimation expérimentale de la sténose | Python, Jupyter, TensorFlow, OpenCV | Prototype fonctionnant sur des images PNG |
| `tpi-deepbridge-24-25-itu-groupe1/` | Visualisation DICOM 2D/3D et intégration de l'API Python | C#, .NET 8, WinForms, OpenTK | Version historique limitée à Windows |
| `Visualisation-CrossPlateform/` | Évolution multiplateforme du visualiseur | C#, .NET 8, Avalonia | Migration en cours, visualisation 2D disponible |

## 1. StenoseDetection U-Net

### Objectif

Segmenter les carotides gauche et droite sur des coupes 2D, générer des masques et estimer leur rétrécissement à partir des aires détectées.

Le notebook travaille actuellement sur des images PNG pré-extraites, pas directement sur les fichiers DICOM.

### Démarrage rapide

Depuis la racine du dépôt :

```bash
cd StenoseDetection_U-Net
python3 -m venv .venv
source .venv/bin/activate           # Linux ou macOS
python -m pip install -r requirements.txt jupyter
python -m jupyter notebook main.ipynb
```

Sous Windows PowerShell, l'activation de l'environnement devient :

```powershell
.venv\Scripts\Activate.ps1
```

Exécuter ensuite toutes les cellules du notebook dans l'ordre.

### Entrées et résultats

- `input/` contient les images PNG à analyser
- `carotide_detector_v2.h5` contient le modèle U-Net
- `result/mask/` reçoit les masques prédits
- `result/overlay/` reçoit les superpositions image/masque
- `config.ini` contient la taille d'image et le seuil de segmentation

Une API Flask expérimentale est également présente dans `flask_api.py`. Certaines de ses dépendances ne figurent pas dans `requirements.txt` :

```bash
python -m pip install flask flask-cors pillow pydicom
python flask_api.py
```

Elle est ensuite accessible sur `http://localhost:5000`, avec un contrôle de disponibilité sur `/api/health`.

## 2. Visualiseur historique WinForms

### Objectif

Explorer des séries DICOM, afficher leurs coupes en 2D et en 3D, localiser la région du cou et transmettre des images au prototype Python de détection.

### Prérequis

- Windows 10 ou 11
- .NET SDK 8
- Visual Studio 2022 avec la charge de travail Desktop .NET, ou la CLI `dotnet`
- Un dossier contenant des séries au format `*.dcm`

### Démarrage rapide

Le chemin initial des données est codé dans `MainForm.cs`, dans la variable `defaultDirectory`. Il doit pointer vers le dossier parent des dossiers de séries.

Depuis PowerShell :

```powershell
cd tpi-deepbridge-24-25-itu-groupe1
dotnet restore DeepBridgeWindowsAppCore.csproj
dotnet run --project DeepBridgeWindowsAppCore.csproj
```

Il est aussi possible d'ouvrir `DeepBridgeWindowsAppCore.sln` dans Visual Studio.

### Détection de sténose

Le bouton de détection utilise une API Python locale. Dans un premier terminal :

```powershell
cd tpi-deepbridge-24-25-itu-groupe1\StenoseDetection_U-Net
python -m venv .venv
.venv\Scripts\Activate.ps1
python -m pip install -r requirements_api.txt pydicom
python flask_api.py
```

Lancer ensuite l'application C# dans un second terminal. Le script `LANCER_PROJET_COMPLET.bat` peut automatiser ce double démarrage après la première compilation.

## 3. Visualiseur multiplateforme Avalonia

### Objectif

Proposer une interface DICOM utilisable sur Windows, Linux et macOS, en séparant le moteur métier `DeepBridge.Core` de l'interface `DeepBridge.Cross`.

### Prérequis

- .NET SDK 8 ou une version plus récente capable de cibler .NET 8
- Un environnement graphique Windows, Linux ou macOS
- Un dossier parent contenant des sous-dossiers de séries DICOM

### Démarrage rapide

Depuis la racine du dépôt :

```bash
cd Visualisation-CrossPlateform
dotnet restore DeepBridge.Cross/DeepBridge.Cross.csproj
dotnet run --project DeepBridge.Cross/DeepBridge.Cross.csproj
```

Dans l'application :

1. Sélectionner un dossier parent
2. Choisir une série DICOM dans la liste
3. Ouvrir le visualiseur
4. Parcourir les coupes et ajuster le fenêtrage
5. Utiliser la localisation heuristique du cou si nécessaire

Il faut cibler directement `DeepBridge.Cross/DeepBridge.Cross.csproj`. La solution globale contient aussi l'ancien projet WinForms, qui reste spécifique à Windows.

### État actuel

- La lecture DICOM, l'aperçu, les métadonnées et la navigation 2D sont présents
- Le réglage du window center/window width est présent
- La localisation heuristique du cou est présente
- L'intégration U-Net et le rendu 3D de l'ancienne version restent à porter
- EvilDICOM produit un avertissement de compatibilité, car cette version du paquet cible .NET Framework plutôt que .NET 8

## Objectif général proposé

> Concevoir un prototype multiplateforme et reproductible d'aide à l'analyse de scanners DICOM, permettant de visualiser une série, de segmenter les carotides et de quantifier une sténose avec des résultats traçables et évaluables.

## Les trois axes de travail

### 1. Unifier et fiabiliser la chaîne technique

- Créer un moteur DICOM unique partagé par l'interface et les outils
- Fournir une CLI pour exécuter et tester une analyse sans interface graphique
- Supprimer progressivement les helpers et traitements dupliqués
- Séparer lecture DICOM, traitement d'image, inférence IA et présentation
- Ajouter configuration, tests automatisés et exécutions reproductibles

### 2. Finaliser l'expérience multiplateforme

Avalonia est déjà intégré et compile. Continuer cette migration paraît plus rentable que recommencer avec aun autre framework comme Maui.

Le parcours cible pourrait être :

1. Importer et vérifier une série DICOM
2. Visualiser et sélectionner la région pertinente
3. Lancer la segmentation
4. Afficher le masque sur les coupes
5. Présenter la mesure, ses limites et son niveau de confiance
6. Exporter un compte rendu technique
7. Visualisation 3D

### 3. Valider et tracer les résultats

Cet axe paraît plus central qu'une simple « base client » :

- Constituer un jeu de validation anonymisé et annoté
- Mesurer Dice/IoU pour la segmentation et l'erreur sur le degré de sténose
- Tester différentes orientations, résolutions et origines DICOM
- Conserver la version du modèle, les paramètres et les résultats d'une analyse
- Documenter clairement ce qui est mesuré et ce qui reste expérimental

Si une base de données est nécessaire, elle devrait gérer des dossiers anonymisés, examens, séries, analyses et historiques plutôt qu'une notion générique de « client ». La protection des données médicales et la traçabilité devront alors faire partie de l'objectif.

## Priorité suggérée

1. Définir une méthode de mesure et des critères de validation
2. Stabiliser le moteur DICOM et une CLI minimale
3. Connecter ce moteur au visualiseur Avalonia
4. Intégrer et évaluer le modèle U-Net
5. Ajouter la persistance uniquement lorsque le format des analyses est stabilisé
