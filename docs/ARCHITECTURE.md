# Architecture

Deux exécutables, un contrat entre les deux, et **la même règle de dépendance des deux
côtés** : le métier ne connaît personne, les adaptateurs connaissent le métier.

```
                    contracts/openapi.yaml
                    (source de vérité)
                            │
        ┌───────────────────┴───────────────────┐
        ▼                                       ▼
   desktop/  (C#, Avalonia)              backend/  (Python, FastAPI)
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

## `desktop/src`

| Projet | Contenu | Dépendances |
|---|---|---|
| `DeepBridge.Dicom` | `Models`, `Imaging` (fenêtrage), `Neck` (détection), `Volume` — calcul pur | **aucune** |
| `DeepBridge.Desktop` | `src/Presentation/` (Views + ViewModels), `src/Infrastructure/` (`Api`, `Reading`, `Rendering`) | Avalonia, EvilDICOM, `DeepBridge.Dicom` |

Les ViewModels orchestrent, ils ne calculent pas. `StenosisAnalysisViewModel` reçoit le
client HTTP et l'encodeur PNG par construction : il se teste sans serveur et sans interface.

### Deux projets, et pourquoi pas trois ni un

`Reading` (EvilDICOM, système de fichiers) a eu son propre projet quelques jours, par
symétrie avec le `domain`/`application`/`infrastructure` du backend. Il ne le méritait
pas : 177 lignes dans deux fichiers, un seul consommateur, et un `.csproj` de plus à
maintenir pour une frontière que personne ne risquait de franchir dans le mauvais sens.
Il est redescendu dans `src/Infrastructure/`, à côté de `Api` et `Rendering`, qui sont
exactement la même chose — des adaptateurs vers le dehors.

**Un projet unique serait allé trop loin.** La séparation qui reste n'est pas une question
de goût : `DeepBridge.Dicom` n'a **aucun** `PackageReference`, et trois réglages de
`DeepBridge.Desktop.csproj` ne sont scopables que par projet — `AllowUnsafeBlocks` (interop
pointeurs du rendu GL), `NoWarn NU1701` (EvilDICOM ne livre qu'un binaire .NET Framework)
et `OutputType=WinExe`. Tout fusionner étendrait ces trois relâchements au calcul pur, et
ferait dépendre d'Avalonia les 25 tests qui n'en ont pas besoin.

La règle qu'on garde tient donc en une phrase : **ce qui calcule ne connaît personne, ce
qui parle au dehors connaît tout le monde.** Une frontière, pas trois.

## Ce qui empêche la structure de dériver

Une règle que rien ne vérifie redevient une intention en trois commits.

- `backend/tests/test_layers.py` lit les imports de `domain/` et `application/` et échoue si
  l'un d'eux touche un framework, un adaptateur ou la configuration.
- `backend/tests/test_contract.py` compare le schéma servi à `contracts/openapi.yaml`.
- Job CI `contrat -> client C#` : régénère le client NSwag, échoue s'il diffère du fichier
  committé.

Côté C#, la séparation tient au **compilateur** : `DeepBridge.Dicom` n'a aucun
`PackageReference`. Un `using EvilDICOM.Core;` ajouté dans le calcul pur ne produit pas une
remarque en revue, il produit `error CS0246` (vérifié en ajoutant la ligne, puis retirée).
Depuis que le nom ne dit plus « Domain », c'est le commentaire en bas de
`DeepBridge.Dicom.csproj` qui porte la consigne — l'y laisser fait partie de la règle.

## Décisions qui portent ce découpage

- **Le cadrage cervical se fait côté client** : le contrat ne transporte que des images
  déjà cadrées, jamais un chemin serveur.
- **NASCET/ECST et la recommandation vivent côté backend**, là où sont les masques.
- **Zéro duplication de la logique décisionnelle** entre C# et Python : une règle qui décide
  vit à un seul endroit. La duplication *structurelle* est, elle, inévitable — les tags
  DICOM, le schéma OpenAPI et les modèles Pydantic décrivent les mêmes données trois fois.
  Elle est tenue honnête par génération et vérification depuis le contrat (client NSwag,
  `test_contract.py`), jamais par recopie manuelle.

Le détail chronologique de ces décisions est dans [`HISTORY.md`](HISTORY.md).

## Deux frontières discutables, et pourquoi elles sont là

### Le cadrage cervical se fait dans le client

**Le prix** : améliorer l'heuristique de détection du cou demande de redéployer le client
lourd, là où le backend se met à jour en un clic. Les seuils calibrés
(`NeckDetectionSettings`) sont compilés dans le binaire.

**Ce qui rend le prix acceptable** : le cadrage n'est jamais une décision finale. La plage
détectée n'est qu'une **proposition** — l'utilisateur la corrige avec les bornes `Min`/`Max`
avant d'analyser. Un mauvais cadrage coûte deux clics au radiologue, pas un redéploiement.

**Ce qui rendrait l'alternative coûteuse** : déporter le cadrage côté serveur veut dire
envoyer la série entière. Une coupe pèse ~57 Ko encodée (mesuré) ; une série TSA en compte
500 à 1 400, soit 28 à 80 Mo par examen. Le plafond, relevé à 128 Mo par #45, l'encaisserait
désormais — l'argument de taille ne suffit plus à lui seul à écarter l'alternative, mais le
prix de redéploiement ci-dessus tient toujours.

**Le jour où l'heuristique bouge souvent**, la sortie n'est pas de déplacer le calcul mais de
sortir les seuils du binaire : les servir depuis le backend, comme `rules.yaml` l'est déjà
pour la conduite à tenir.

### Les erreurs voyagent en enveloppe maison, pas en RFC 7807

Le contrat décrit `{"error": {"code": ..., "message": ...}}` avec **un `code` énuméré**
(`VALIDATION_ERROR`, `NO_IMAGE_PROVIDED`, `STENOSIS_NOT_MEASURABLE`, `REQUEST_TOO_LARGE`,
`MODEL_NOT_LOADED`, `INTERNAL_ERROR`, `HTTP_ERROR`). NSwag en génère un `enum ErrorCode`, et
le ViewModel fait un `switch` dessus — aucun message n'est analysé comme du texte.

RFC 7807 apporterait `type`/`title`/`status`/`detail` en `application/problem+json`, donc un
format reconnu hors du projet. Ce que le client en tirerait de plus est nul ici : il consomme
déjà un code machine typé. La bascule serait une rupture de contrat (nouvelle version d'URL,
client régénéré, ViewModel repris) pour un seul consommateur qui n'y gagne rien. À rouvrir si
un consommateur externe apparaît — là, le standard vaudra son coût.
