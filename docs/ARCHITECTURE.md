# Architecture

Deux exécutables, un contrat entre les deux, et **la même règle de dépendance des deux
côtés** : le métier ne connaît personne, les adaptateurs connaissent le métier.

```
                    contracts/openapi.yaml
                    (source de vérité)
                            │
        ┌───────────────────┴───────────────────┐
        ▼                                       ▼
   frontend/  (C#, Avalonia)             backend/  (Python, FastAPI)
   client lourd : lit le DICOM,          calcule : segmente, mesure,
   cadre le cou, affiche                 recommande
```

## La règle, en une phrase

**Les flèches pointent vers l'intérieur.** `infrastructure` → `application` → `domain`, et
jamais l'inverse. Un module du domaine qui importerait FastAPI ou TensorFlow n'est pas un
détail de style : c'est du métier devenu inutilisable ailleurs, et intestable sans serveur.

Ce n'est pas une architecture inventée pour ce projet : c'est le découpage classique
domaine / cas d'usage / adaptateurs. On n'a introduit qu'**un seul port**, là où il a
vraiment deux implémentations.

## `backend/src`

| Couche | Contenu | Ce qu'elle a le droit d'importer |
|---|---|---|
| `domain/` | `stenosis.py` (NASCET/ECST en mm), `recommendation.py` (parcours de la table), `rules.yaml` | La bibliothèque standard. Rien d'autre. |
| `application/` | `analyze_series.py` (le cas d'usage), `ports.py` (`CarotidSegmenter`) | `domain` |
| `infrastructure/http/` | `app.py`, `routes.py`, `schemas.py` — FastAPI | tout le reste |
| `infrastructure/ml/` | `segmenter.py` (l'adaptateur du port), `model.py`, `preprocess.py`, `postprocess.py` | tout le reste |

Le cas d'usage `analyze_series` reçoit un `CarotidSegmenter` et une table de règles ; il
rend des mesures, des recommandations et des avertissements. Il lève des erreurs **métier**
(`NoDecodableImageError`, `NoMeasurableCarotidError`) : c'est l'adaptateur HTTP qui décide
qu'elles valent `400` ou `422`. Un même cas d'usage servirait une CLI ou un batch sans
changer une ligne.

`app.py` est la **racine de composition** : le seul endroit qui sait que le port de
segmentation est rempli par TensorFlow.

### Pourquoi un seul port

Un port n'existe que s'il a deux côtés réels. `CarotidSegmenter` en a deux : le U-Net en
production, un double dans les tests. Le chargement de `rules.yaml` n'en a qu'un — il reste
donc un appel direct dans la racine de composition, sans interface pour faire joli.

## `frontend/src`

| Projet | Couche | Contenu |
|---|---|---|
| `DeepBridge.Dicom` | `src/Domain/` | `Models`, `Imaging` (fenêtrage), `Neck` (détection), `Volume` — calcul pur, aucun accès disque |
| | `src/Infrastructure/` | `Reading` — EvilDICOM, système de fichiers |
| `DeepBridge.Desktop` | `src/Presentation/` | `Views` (Avalonia) + `ViewModels` |
| | `src/Infrastructure/` | `Api` (client HTTP généré + sa configuration), `Rendering` (bitmaps, PNG, OpenGL) |

Les ViewModels orchestrent, ils ne calculent pas. `StenosisAnalysisViewModel` reçoit le
client HTTP et l'encodeur PNG par construction : il se teste sans serveur et sans interface.

## Ce qui empêche la structure de dériver

Une règle que rien ne vérifie redevient une intention en trois commits.

- `backend/tests/test_layers.py` lit les imports de `domain/` et `application/` et échoue si
  l'un d'eux touche un framework, un adaptateur ou la configuration.
- `backend/tests/test_contract.py` compare le schéma servi à `contracts/openapi.yaml`.
- Job CI `contrat -> client C#` : régénère le client NSwag, échoue s'il diffère du fichier
  committé.

Côté C#, la séparation `Domain` / `Infrastructure` tient aujourd'hui à la convention et à la
revue : les deux couches vivent dans le même projet. Les scinder en deux `.csproj` la ferait
tenir par le compilateur — à faire le jour où quelqu'un l'aura enfreinte, pas avant.

## Décisions qui portent ce découpage

- **Le cadrage cervical se fait côté client** : le contrat ne transporte que des images
  déjà cadrées, jamais un chemin serveur.
- **NASCET/ECST et la recommandation vivent côté backend**, là où sont les masques.
- **Zéro duplication entre C# et Python** : une règle métier vit à un seul endroit.

Le détail chronologique de ces décisions est dans [`../HISTORY.md`](../HISTORY.md).
