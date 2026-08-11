# Cadre réglementaire — ce qu'on a le droit de faire avec ce dataset

> Note d'équipe, pas un avis juridique. Elle fixe ce que le code s'autorise et ce qu'il
> s'interdit, pour que les issues #30, #32 et #36 se décident sur une base écrite plutôt
> qu'au cas par cas. Les points marqués **à confirmer** relèvent du responsable du dataset
> (Gregory Galli) ou du DPO de l'établissement, pas d'un choix technique.

## 1. Le statut des données, mesuré et non supposé

`docs/DATASET.md` a mesuré ce que le dataset contient. Trois constats commandent tout le
reste.

**Les études DICOM sont pseudonymisées, pas anonymes.** `PatientID` est numérique,
`PatientName` vaut `CT_<PatientID>`, `PatientBirthDate` est vide. Ce qui s'affiche à
l'écran n'est donc pas un nom de patient : c'est un pseudonyme. Le constat de #31 (« le nom
du patient s'affiche, elles ne sont donc pas anonymes ») est corrigé sur la forme et
confirmé sur le fond — pseudonymisé reste une **donnée à caractère personnel** au sens du
RGPD (considérant 26), et une donnée de santé relève de l'article 9.

**Le tableur porte des quasi-identifiants malgré son nom.** `BaseCarotideAnonymisée.xlsx`
contient la date de naissance complète (`DDN`) et la date d'intervention (`DI`), plus le
sexe. Date de naissance + date d'acte + établissement est un triplet ré-identifiant en
pratique. **Le fichier est pseudonymisé, pas anonymisé** ; son nom affirme le contraire et
ne doit pas être pris pour un fait.

**Conséquence directe : le RGPD s'applique intégralement au dataset.** Aucune des
exemptions liées aux données anonymes n'est mobilisable.

## 2. Base légale et finalité — à confirmer

Ce que nous savons : usage **académique, dans un projet d'enseignement**, sur un dataset
transmis par un enseignant-chercheur de l'université. Aucun acte de soin, aucun patient
réel exposé à une décision produite par l'application.

À confirmer avant toute diffusion hors de l'équipe :

- La **convention** entre le CHU de Nice et l'université couvre-t-elle un usage
  pédagogique par des étudiants, et jusqu'où ?
- Le traitement est-il déclaré sous une **méthodologie de référence** (MR-004 couvre la
  recherche n'impliquant pas la personne humaine) ou inscrit au registre des traitements de
  l'établissement ?
- Qui est **responsable de traitement** — le CHU, l'université, l'enseignant ? Nous sommes
  au mieux sous-traitants, jamais responsables.

Tant que ces trois points ne sont pas écrits, l'équipe se tient au périmètre le plus
étroit compatible avec le travail : le dataset reste sur les postes de l'équipe, et rien
n'en sort.

## 3. Ce que le code s'autorise, ce qu'il s'interdit

| | Règle |
|---|---|
| **Autorisé** | Lire le dataset depuis un dossier local, en lecture seule. |
| **Autorisé** | Afficher le pseudonyme, l'âge, le sexe et la date d'examen dans l'interface. |
| **Autorisé** | Envoyer des coupes au service d'inférence **tant qu'il écoute en loopback** (`127.0.0.1` / `localhost`). La donnée ne quitte pas la machine. |
| **Interdit** | Committer quoi que ce soit du dataset — `data/` est ignoré, y compris une version « nettoyée » ou un extrait. |
| **Interdit** | Toute donnée patient dans les logs, les tests, les fixtures et les messages d'erreur (règle déjà en vigueur, ici motivée). |
| **Interdit** | Envoyer des coupes ou des métadonnées vers un hôte distant, quel qu'il soit, y compris un service d'inférence hébergé ailleurs. |
| **Interdit** | Écrire sur disque, hors de `data/`, un fichier contenant une donnée patient — voir §4. |

Le premier « interdit » de transport a une traduction technique immédiate et vérifiable :
**`DEEPBRIDGE_API_URL` pointant ailleurs qu'en loopback sort du cadre posé ici.** Aucune
configuration de ce genre ne doit être commitée ni documentée comme un usage nominal.

## 4. Conséquences sur les issues ouvertes

### #30 / #25 — stockage et mémoire entre deux lancements

L'HDS (art. L.1111-8 CSP) vise l'hébergement de données de santé **pour le compte d'un
tiers**. Un fichier écrit par l'application sur le poste de son propre utilisateur n'est pas
un hébergement pour compte de tiers : **le stockage local ne déclenche pas la certification
HDS.** Un stockage partagé entre postes, lui, la déclenche — et sort du périmètre du
projet.

D'où la découpe, qui recoupe celle déjà proposée dans #25 :

- **Autorisé sans autre condition** : préférences d'interface — dernier dossier racine,
  dossiers récents, préréglage de fenêtrage. Un chemin de dossier n'est pas une donnée de
  santé.
- **Autorisé sous condition** : études récentes et résultats d'analyse (NASCET/ECST,
  recommandation, `rule_id`). C'est une donnée de santé pseudonymisée. Conditions :
  fichier local au profil utilisateur, **jamais dans le dépôt**, purge explicite offerte à
  l'utilisateur, et aucune donnée directement identifiante au-delà du pseudonyme DICOM.
- **Hors périmètre** : tout historique partagé entre plusieurs postes, donc toute base
  côté service.

Le chiffrement au repos n'est pas exigé par cette découpe : le dataset lui-même est déjà
en clair sur le même disque, chiffrer le seul historique protégerait la copie et pas
l'original. **La mesure qui protège réellement, c'est le chiffrement du disque du poste**
(BitLocker / LUKS / FileVault) — organisationnelle, pas applicative.

### #32 — authentification et journal d'accès

Le niveau d'authentification découle de qui utilise l'application. Dans le périmètre retenu
ici — postes de l'équipe, dataset pédagogique, aucun acte de soin — **l'authentification
forte (annuaire hospitalier, carte CPS) n'est pas justifiée** et son absence n'est pas la
lacune que #32 décrivait. Ce qui reste justifié, et qui devient le périmètre de #32 :

- Un **journal d'accès local** : quelle étude ouverte, quand, quelle analyse lancée. Il ne
  porte que le pseudonyme DICOM, jamais autre chose.
- Une **identification légère** (un nom d'opérateur saisi au lancement) si et seulement si
  le journal doit distinguer plusieurs utilisateurs sur un même poste.

Un compte local avec mot de passe donnerait l'apparence d'un contrôle d'accès sans en être
un — le dataset reste lisible dans le système de fichiers à côté. #32 ne doit pas en
implémenter un. **La dépendance de #32 à cette note est levée.**

### #36 — analyse automatique à l'ouverture

Envoyer des coupes sans acte explicite de l'utilisateur est acceptable **parce que le
service est en loopback** : aucun transfert vers un tiers n'a lieu, donc aucune divulgation
à consentir. Ce raisonnement s'effondre le jour où l'URL du service pointe ailleurs. Deux
conditions, à tenir dans le code de #36 :

1. Le déclenchement automatique est conditionné à une URL de service en loopback. Hors
   loopback, l'analyse redevient une action explicite de l'utilisateur.
2. Le disclaimer renvoyé par l'API reste visible et non contournable, y compris quand le
   résultat arrive sans avoir été demandé.

### Dispositif médical (MDR 2017/745)

Un logiciel produisant une recommandation thérapeutique entre dans le champ du MDR. Le
projet **n'y prétend pas** : il n'est ni marqué CE, ni validé cliniquement, et ne doit pas
être utilisé pour une décision réelle. La conséquence tenue dans le code est celle déjà en
place — le `disclaimer` renvoyé par l'API est affiché et non masquable. Toute évolution qui
le rendrait contournable est un changement de nature du produit, pas une amélioration
d'ergonomie.

## 5. Ce qui reste à confirmer

Par ordre d'impact sur le code :

1. **Périmètre de la convention CHU ↔ université** : usage pédagogique étudiant couvert ou
   non ? Bloque toute diffusion du travail au-delà de l'équipe et de la soutenance.
2. **Responsable de traitement et base légale** (§2). N'empêche pas de coder dans le
   périmètre du §3, mais doit figurer au rapport.
3. **Durée de conservation et purge** du dataset local après la soutenance. À défaut de
   réponse : suppression des copies locales à la fin du projet, et c'est la position par
   défaut de l'équipe.
4. Le nom `BaseCarotideAnonymisée.xlsx` est-il une **erreur d'intitulé**, ou le CHU
   considère-t-il ce fichier comme anonyme ? La réponse change qui porte la responsabilité
   de la ré-identification possible par `DDN` + `DI`.
