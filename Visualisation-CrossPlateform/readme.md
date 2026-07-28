# README - DeepBridge DICOM Viewer

## Introduction

DeepBridge DICOM Viewer est une application de visualisation d'images DICOM en 2D et 3D. Elle a été développée dans le cadre du projet DeepBridge, un projet de recherche en collaboration avec le CHU de Nice.

## Contexte

Le projet s’appuie sur le travail existant :  
🔗 [DeepBridge DICOM Viewer](https://github.com/Master-2-MIAGE-MBDS/projets-d-innovation-24-25-barrali-choubrac-colin)

Le projet original était conçu exclusivement pour Windows, ce qui limitait fortement son accessibilité pour les utilisateurs utilisant Linux ou macOS. Cette contrainte a rendu le lancement et l'utilisation du projet difficile pour la majorité des membres du groupe, notamment ceux travaillant sur d'autres systèmes d'exploitation.

Pour répondre à ce problème, nous avons entrepris une refonte du projet afin de le rendre multiplateforme, grâce à l'utilisation de la technologie Avalonia, un framework moderne permettant de développer des applications graphiques compatibles Windows, Linux et macOS.

## Objectifs de la refonte

- Rendre l'application accessible sur toutes les plateformes majeures.
- Faciliter le déploiement et l'utilisation pour tous les membres et utilisateurs.
- Moderniser l'architecture graphique en utilisant Avalonia pour une interface plus flexible et performante.
- Préparer le terrain pour intégrer des fonctionnalités avancées comme la détection de stenose par IA.

## État actuel

La refonte est encore en cours. Les fonctionnalités restantes à implémenter sont :

- Rendu 3D : visualisation avancée des éléments du projet.
- Détection de coups par IA : intégration de l'algorithme développé dans le projet initial par un collègue.

Malgré ces éléments en attente, le projet est déjà fonctionnel et peut être lancé sur toutes les plateformes.

## Prérequis

- .NET SDK : version 10.0 ou supérieure
- Visual Studio : 2022 ou version ultérieure
- Packages NuGet (installés automatiquement via le fichier projet) :
  - EvilDICOM (version 3.0.8998.340)
  - Avalonia

## 📁 Structure du projet

```
/
│
├── DeepBridge.Core/      # Projet contenant les classes utilitaires
│
├── DeepBridge.Cross/    # Projet contenant le projet multiplateforme
│
├── DeepBridgeWindowsAppCore/   # Projet contenant le projet initial
│
└── ...
```

## Membres du projet

| Nom complet                               | Numéro |
| ----------------------------------------- | ------ |
| 👤 ANDRIANTSILAVINA Tina                  | n°9    |
| 👤 MAHEFARISON Itokiana Ghislain          | n°15   |
| 👤 RABEMIARINTSOA Christy Jedidiah        | n°17   |
| 👤 RANDRIAMAROSAINA Sombiniaina Fitahiana | n°43   |
| 👤 RANDRIANIFANANA Petit Jean Clavel      | n°46   |
