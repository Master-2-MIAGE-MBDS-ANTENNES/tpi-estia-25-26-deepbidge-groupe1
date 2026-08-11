# Cadre réglementaire — ce qu'on a le droit de faire, aujourd'hui et en cible

> Note d'équipe, pas un avis juridique. Elle fixe ce que le code s'autorise et ce qu'il
> s'interdit, pour que les issues #30, #32 et #36 se décident sur une base écrite. Les points
> marqués **à confirmer** relèvent du responsable du dataset ou du DPO de l'établissement,
> pas d'un choix technique.

## 1. Deux régimes, et pourquoi cette note les sépare

**Régime A — aujourd'hui.** Projet pédagogique. Dataset pseudonymisé transmis par un
enseignant-chercheur, exploité sur les postes de l'équipe. Aucun acte de soin, aucun patient
réel exposé à une décision produite par l'application.

**Régime B — la cible annoncée.** L'outil est destiné à être mis à disposition dans les
hôpitaux de Nice, sur des **données de patients réels, en cours de prise en charge**. Ce
n'est pas le même produit sous un autre décor : c'est un changement de nature juridique.

Toute la difficulté d'ingénierie tient en une question, et cette note ne sert qu'à y
répondre : **quelles décisions peut-on remettre à plus tard sans se piéger ?**

| | Décision |
|---|---|
| **Reportable** — se change en quelques jours le moment venu | Préférences en JSON plutôt qu'en base. Absence d'écran de connexion. Analyse automatique conditionnée au loopback. Chiffrement du stockage local. La source des images (dossier local plutôt que PACS), **à condition** que rien au-dessus de la couche de lecture ne suppose un chemin de fichier. |
| **Non reportable** — se rattrape mal ou pas du tout | La qualification dispositif médical. La traçabilité qui porte une identité d'opérateur. Le fait de traiter tout champ d'identité DICOM comme identifiant. La mesure de fiabilité du modèle (#11). |

Le critère n'est pas « est-ce exigé aujourd'hui », c'est **« est-ce qu'attendre coûte plus
cher que faire »**. Un écran de connexion s'ajoute en une journée. Un journal d'audit qui,
pendant un an, n'a enregistré personne ne se répare pas rétroactivement : les entrées
passées sont perdues. C'est la seule raison pour laquelle certaines lignes du régime B
descendent dans le code dès maintenant.

## 2. Le statut des données

### Aujourd'hui, mesuré et non supposé

`docs/DATASET.md` a mesuré ce que le dataset contient. Deux constats commandent la suite.

**Les études DICOM sont pseudonymisées, pas anonymes.** `PatientID` est numérique,
`PatientName` vaut `CT_<PatientID>`, `PatientBirthDate` est vide. Ce qui s'affiche à l'écran
n'est donc pas un nom de patient : c'est un pseudonyme. Le constat de #31 (« le nom du
patient s'affiche, elles ne sont donc pas anonymes ») est corrigé sur la forme et confirmé
sur le fond — pseudonymisé reste une **donnée à caractère personnel** (RGPD, considérant
26), et une donnée de santé relève de l'article 9.

**Le tableur porte des quasi-identifiants malgré son nom.**
`BaseCarotideAnonymisée.xlsx` contient la date de naissance complète (`DDN`), la date
d'intervention (`DI`) et le sexe. Date de naissance + date d'acte + établissement
ré-identifie en pratique. **Le fichier est pseudonymisé, pas anonymisé** ; son nom affirme
le contraire et ne doit pas être pris pour un fait.

Conséquence : même en régime A, aucune exemption liée aux données anonymes n'est
mobilisable. Le RGPD s'applique intégralement.

### En cible

Les données arrivent **directement identifiantes** : nom réel, date de naissance, IPP,
rattachées à un patient vivant en cours de prise en charge. La pseudonymisation du dataset
d'étude est un accident favorable du régime A, pas une propriété du produit.

**Règle qui en découle, applicable dès maintenant : tout champ d'identité DICOM est traité
comme identifiant, sans exception.** C'est déjà la règle du dépôt (aucune donnée patient
dans les logs, les tests, les fixtures) ; elle cesse d'être de l'hygiène et devient une
contrainte de conception. Du code écrit aujourd'hui en supposant que `PatientName` est
inoffensif serait une mine posée pour le régime B.

## 3. Régime A — ce que le code s'autorise et s'interdit aujourd'hui

| | Règle |
|---|---|
| **Autorisé** | Lire le dataset depuis un dossier local, en lecture seule. |
| **Autorisé** | Afficher pseudonyme, âge, sexe et date d'examen dans l'interface. |
| **Autorisé** | Envoyer des coupes au service d'inférence **tant qu'il écoute en loopback** (`127.0.0.1`). La donnée ne quitte pas la machine. |
| **Interdit** | Committer quoi que ce soit du dataset — `data/` est ignoré, y compris un extrait ou une version « nettoyée ». |
| **Interdit** | Toute donnée patient dans les logs, les tests, les fixtures et les messages d'erreur. |
| **Interdit** | Envoyer coupes ou métadonnées vers un hôte distant, y compris un service d'inférence hébergé ailleurs. |
| **Interdit** | Écrire hors de `data/` un fichier contenant une donnée patient sans les conditions du §5. |

La règle de transport a une traduction technique vérifiable : **`DEEPBRIDGE_API_URL`
pointant ailleurs qu'en loopback sort du cadre du régime A.** Aucune configuration de ce
genre ne doit être commitée ni documentée comme usage nominal.

## 4. Régime B — ce que le déploiement hospitalier ajoute

### 4.1 Dispositif médical : la contrainte dominante

Un logiciel qui produit une **recommandation thérapeutique** (opérer / traiter / surveiller)
et qui est mis à disposition de cliniciens pour une prise en charge réelle entre dans le
champ du **règlement MDR 2017/745**. La règle 11 de son annexe VIII classe les logiciels
d'aide à la décision diagnostique ou thérapeutique en **classe IIa au minimum**, et plus
haut si la décision peut conduire à une atteinte grave.

Ce n'est pas une case à cocher tardive. Cela suppose un marquage CE, un système de management
de la qualité (ISO 13485), une gestion des risques (ISO 14971), une évaluation clinique, et
une surveillance après commercialisation. **C'est un projet parallèle au développement, de
l'ordre de l'année, pas une tâche de fin de backlog.**

Ce que l'équipe tient dès maintenant, et qui n'a de valeur que si c'est tenu depuis le début :

- **La décision reste traçable et rejouable.** Chaque recommandation porte déjà sa règle
  (`rule_id`) et la version de la table (`rules_version`). C'est ce qui permettra de dire,
  a posteriori, pourquoi le logiciel a proposé ceci à ce patient ce jour-là.
- **Le logiciel ne décide jamais seul.** Le `disclaimer` renvoyé par l'API reste affiché et
  non contournable. Toute évolution qui le rendrait masquable change la nature du produit.
- **La table de règles reste déclarative et versionnée**, amendable par un référent médical
  sans recompiler. C'est la forme qu'une évaluation clinique peut auditer.
- **La fiabilité du modèle (#11) devient un prérequis réglementaire**, pas une bonne
  pratique. Un dispositif dont la performance n'est pas mesurée n'est pas évaluable, donc
  pas marquable. #11 est sur le chemin critique des deux régimes, pour deux raisons
  différentes.

### 4.2 Hébergement : qui héberge pour le compte de qui

L'HDS (art. L.1111-8 CSP) vise l'hébergement de données de santé **pour le compte d'un
tiers**. Trois situations, trois réponses :

| Situation | HDS |
|---|---|
| Fichier écrit par l'application sur le poste de son propre utilisateur | Pas un hébergement pour compte de tiers. **Non déclenché.** |
| Application et données à l'intérieur du SI du CHU | Le CHU héberge ses propres données. **Non déclenché pour nous** — mais l'outil doit s'insérer dans son SI, pas à côté. |
| Nous hébergeons un service ou une base pour le compte du CHU | **Déclenché.** Certification HDS obligatoire. |

**Conséquence de conception : le produit ne doit pas rendre la troisième situation
inévitable.** Un service d'inférence centralisé que nous exploiterions y conduit tout droit.
Un service déployé dans le SI de l'établissement, non. Cela ne coûte rien de le décider
maintenant, et cher de le découvrir plus tard.

### 4.3 Accès et traçabilité

En régime B, l'authentification n'est plus discutable : accès nominatif, contre l'annuaire
de l'établissement ou par carte CPS, et journal d'accès conservé. Le niveau exact se décide
avec la DSI du CHU, pas par nous.

**Ce qui descend dans le code dès aujourd'hui, et rien de plus : le journal d'accès porte
une identité d'opérateur.** Un journal qui n'enregistre personne pendant un an est un
journal à jeter — c'est exactement le cas « attendre coûte plus cher que faire » du §1. Le
reste (écran de connexion, annuaire, CPS) est reportable sans dette.

### 4.4 Transport et chiffrement

L'API tourne aujourd'hui en HTTP sur `127.0.0.1`, ce qui est sans objet en loopback. En
régime B, dès que le service n'est plus sur la machine du poste : TLS obligatoire, et
autorisation sur l'API — qui n'en a aujourd'hui aucune.

Le rattrapage est modéré et **reportable**, à une condition : que rien dans le contrat ni
dans le client ne suppose le loopback. L'URL est déjà configurable
(`DEEPBRIDGE_API_URL`), donc cette condition est tenue sans effort.

### 4.5 D'où viennent les images à l'hôpital, et ce que ça change pour l'ergonomie

Aujourd'hui l'application demande à l'utilisateur de désigner un dossier, puis une série
parmi une vingtaine. **Ce geste n'existe pas à l'hôpital.** Aucun radiologue ni chirurgien
ne parcourt une arborescence de fichiers : il ne voit jamais un `.dcm`.

Le circuit réel, sous réserve de confirmation par la DSI du CHU :

1. Le **RIS** (système d'information de radiologie) porte la demande d'examen et le
   rendez-vous. Il alimente la **worklist** du scanner (DICOM Modality Worklist), qui
   pousse l'identité du patient et de l'examen dans la machine — personne ne retape un nom.
2. Le scanner produit les coupes et les envoie au **PACS** (l'archive d'imagerie) par
   DICOM C-STORE. Le PACS est la source de vérité des images, pas un disque.
3. Le clinicien ouvre l'examen depuis une console PACS ou depuis le **DPI** (dossier
   patient informatisé), généralement en *contexte* : le bon patient et le bon examen
   s'ouvrent sans recherche.
4. Le compte rendu repart dans le RIS, et les mesures produites par un outil tiers ne
   comptent que si elles reviennent **dans le dossier**, pas si elles restent dans l'outil.

Les deux façons standard pour un outil tiers de s'y brancher :

| Voie | Ce que c'est |
|---|---|
| **DICOM Q/R** (C-FIND / C-MOVE) | Le dialogue historique. Chaque partie déclare son `AE Title`, son hôte et son port ; la DSI configure les deux bouts. |
| **DICOMweb** (QIDO-RS, WADO-RS, STOW-RS) | Le même besoin en HTTP : chercher, récupérer, réécrire. Plus simple à intégrer quand le PACS le propose. |

Le renvoi des résultats passe par les mêmes tuyaux, sous forme de **DICOM SR** (compte rendu
structuré), de **capture secondaire** (l'image annotée) ou de **GSPS** (un calque
d'annotations superposable). Les profils **IHE** — `SWF` pour le flux programmé,
`IID` pour lancer un visualiseur sur une étude donnée — décrivent ces enchaînements.

**Ce que ça impose au produit, et qui recoupe des issues déjà ouvertes :**

- **Le sélecteur de dossier est un artefact du régime A.** #15 a raison de vouloir partir du
  flux de travail plutôt que de l'arborescence : en cible, l'entrée est une worklist ou une
  étude ouverte en contexte, jamais un `Browse`.
- **Le choix de la série doit être automatique.** La règle est déjà connue et écrite
  (`SeriesDescription` commençant par `TSA`). Présenter vingt dossiers à un chirurgien pour
  qu'il devine lequel porte les carotides est exactement ce que le régime B interdit.
- **Les résultats doivent pouvoir repartir vers le PACS.** C'est la vraie réponse au point 3
  de #25 : en cible, l'historique des analyses **n'a pas à vivre dans une base à nous**, il
  vit dans le dossier patient. Un SQLite local serait une copie non réconciliée d'une source
  de vérité qui existe déjà ailleurs.
- **#29 (plusieurs études ouvertes) décrit un besoin réel du métier** : comparer l'examen du
  jour aux antériorités du même patient. C'est un geste standard de poste de lecture, pas un
  confort.
- **L'identité vient du PACS**, donc rien à saisir — ce qui renforce le §4.3 : ce qu'il faut
  savoir, c'est *qui consulte*, pas *qui est consulté*.

**La contrainte d'ingénierie qui en sort, et elle est peu coûteuse aujourd'hui :** garder la
lecture des images derrière une frontière étroite, pour que « lire un dossier local » et
« récupérer une étude depuis un PACS » soient interchangeables. Concrètement, rien au-dessus
de `Infrastructure/Reading/` ne doit manipuler un chemin de fichier. C'est ce qui rend la
ligne « source des images » du §1 réellement reportable — sans quoi elle ne le serait pas.

**Rien de tout cela ne se déploie sans la DSI** : titres AE, ouvertures réseau, environnement
de recette, et validation avant mise en production. C'est un projet d'intégration, à mener
avec eux dès que le régime B est daté.

## 5. Conséquences sur les issues ouvertes

### #30 / #25 — stockage et mémoire entre deux lancements

Découpe retenue, conforme à celle que #25 proposait :

- **Sans condition** : préférences d'interface — dernier dossier racine, dossiers récents,
  préréglage de fenêtrage. Un chemin de dossier n'est pas une donnée de santé.
- **Sous conditions** : études récentes et résultats d'analyse (NASCET/ECST, recommandation,
  `rule_id`). Donnée de santé pseudonymisée. Conditions : fichier local au profil
  utilisateur, jamais commité, **purge explicite offerte à l'utilisateur**, aucun
  identifiant direct au-delà du pseudonyme DICOM.
- **Hors périmètre** : tout historique partagé entre postes — en régime B, c'est le §4.2,
  troisième ligne, et le §4.5 dit où cet historique vit réellement : dans le PACS et le
  dossier patient, pas dans une base à nous. **C'est l'argument décisif contre SQLite**, et
  il ne vient pas de l'effectif ni du RGPD mais de l'existence d'une source de vérité
  ailleurs.

Le « dernier dossier ouvert » est lui aussi une affordance du régime A — en cible il n'y a
pas de dossier. Il reste bon à livrer maintenant : il coûte quelques lignes, sert tous les
jours d'ici la soutenance, et disparaît sans dette le jour où l'entrée devient une worklist.

Le chiffrement au repos n'est pas exigé en régime A : le dataset est déjà en clair sur le
même disque, chiffrer la seule copie protégerait moins que l'original. La mesure qui protège
réellement est le **chiffrement du disque du poste** (BitLocker / LUKS / FileVault) —
organisationnelle. En régime B, elle devient une exigence d'exploitation, pas une option.

### #32 — authentification et journal d'accès

**En régime A**, un compte local avec mot de passe donnerait l'apparence d'un contrôle
d'accès sans en être un : le dataset reste lisible dans le système de fichiers à côté. Il ne
faut pas en implémenter un « pour voir ».

**En régime B, l'authentification est obligatoire** et se décide avec la DSI. #32 n'est donc
pas une issue qui rétrécit — c'est une issue dont **la moitié est reportable et l'autre
non** :

- **À faire maintenant** : le journal d'accès local (quelle étude ouverte, quand, quelle
  analyse lancée), **portant une identité d'opérateur** dès la première ligne écrite. En
  régime A cette identité peut être le compte de session du poste ; ce qui compte est que
  le champ existe et soit rempli.
- **Reportable** : l'écran de connexion, l'annuaire, la CPS.

La dépendance de #32 à #31 est levée : elle peut démarrer sur sa moitié non reportable.

### #36 — analyse automatique à l'ouverture

En régime A, envoyer des coupes sans acte explicite est acceptable **parce que le service
est en loopback** : aucun transfert vers un tiers, donc rien à consentir. Ce raisonnement
tombe dès que l'URL pointe ailleurs. Deux conditions à tenir dans le code de #36 :

1. Le déclenchement automatique est **conditionné à une URL de service en loopback**. Hors
   loopback, l'analyse redevient une action explicite de l'utilisateur.
2. Le `disclaimer` reste visible et non contournable, y compris quand le résultat arrive
   sans avoir été demandé.

La condition 1 n'est pas un garde-fou provisoire : c'est exactement la frontière qui, en
régime B, sépare « le poste analyse localement » de « des images partent sur le réseau de
l'établissement ». Elle survit au changement de régime.

## 6. Ce qui reste à confirmer

Par ordre d'impact :

1. **Le calendrier et le porteur du régime B.** Un déploiement au CHU suppose un
   responsable de traitement, une DSI, et une décision sur le marquage CE. Tant que ces
   trois-là ne sont pas nommés, le §4 est une projection d'ingénierie, pas un plan.
2. **Le circuit d'imagerie réel du CHU** (§4.5) : quel PACS, expose-t-il DICOMweb ou
   seulement du Q/R, l'outil serait-il lancé depuis le DPI ou en poste autonome, et les
   résultats doivent-ils repartir en DICOM SR ? Tout le §4.5 est une description du
   *standard*, pas de leur installation — à faire confirmer par la DSI avant d'en tirer une
   architecture.
3. **Périmètre de la convention CHU ↔ université** pour le régime A : usage pédagogique
   étudiant couvert ou non ? Bloque toute diffusion au-delà de l'équipe et de la soutenance.
4. **Base légale et responsable de traitement** du traitement actuel. N'empêche pas de coder
   dans le périmètre du §3, mais doit figurer au rapport.
5. **Durée de conservation et purge** du dataset local après la soutenance. À défaut de
   réponse : suppression des copies locales en fin de projet, position par défaut de
   l'équipe.
6. Le nom `BaseCarotideAnonymisée.xlsx` est-il une **erreur d'intitulé**, ou le CHU
   considère-t-il ce fichier comme anonyme ? La réponse change qui porte la responsabilité
   de la ré-identification possible par `DDN` + `DI`.
