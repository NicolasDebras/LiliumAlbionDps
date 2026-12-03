# Lilium DPS Meter

DPS meter pour **Albion Online** (client lourd Windows, WPF / .NET 8) au thème Lilium (noir & lilas, comme le site).

- **Page principale** : tableau complet par joueur (dégâts, DPS, soins, HPS, parts, dégâts et soins reçus, coups,
  moyenne, plus gros coup), répartition **par sort** et **courbe dans le temps** du joueur sélectionné,
  **historique** des 10 derniers combats et **fame** gagnée (combat, cumulée depuis le lancement, fame/heure),
  la cumulée répartie en **PvE**, **kill fame** (PvP) et **craft**.
- **Session PvP** (page principale, bascule « PvE / Session PvP ») : votre groupe contre les joueurs sur toute la soirée,
  tous combats confondus : kills, morts, dégâts et soins sur des joueurs (mobs exclus), DPS sur le temps de combat,
  dégâts reçus, kill fame, et le fil des kills et morts du groupe.
- **Mode compact** : la petite fenêtre par-dessus le jeu, qui classe les joueurs par dégâts ou par soins
  et copie un résumé à coller sur Discord.

## Fonctionnement

Le meter **écoute passivement** le trafic UDP du jeu (protocole Photon, ports 5055/5056) avec Npcap,
comme les outils de stats tolérés par Sandbox Interactive. Il ne lit pas la mémoire du jeu,
n'injecte rien, ne modifie rien et n'envoie aucune donnée de jeu. Ses seules requêtes réseau : la recherche
d'une nouvelle version sur les Releases GitHub au démarrage (désactivable, voir « Mises à jour ») et, avec l'option
**Icônes des sorts** (activée par défaut, ⚙ pour la couper), le téléchargement des icônes sur le CDN officiel
`render.albiononline.com` (seul l'identifiant public du sort est demandé ; icônes gardées dans `icons\`, une seule
fois par sort).

- `HealthUpdate` / `HealthUpdates` : variation de vie d'une cible et auteur. Négative : dégâts, positive : soin.
  Le paramètre « sort » donne l'index du sort dans `spells.xml` du jeu : il sert à la répartition par sort.
- `NewCharacter` : associe les ids d'objets aux noms des joueurs visibles.
- Réponse `Join` (changement de zone) : identifie le joueur local et sa guilde, mis en avant dans le classement.
- `UpdateFame` : fame gagnée par le joueur local (le jeu n'envoie pas celle des autres).
- `Kill` : un joueur en tue un autre à portée (victime, tueur, guildes) ; le jeu n'envoie pas les assists.

Seuls les auteurs connus comme **joueurs** sont comptés : les mobs ne figurent pas au classement
(mais les dégâts qu'ils infligent aux joueurs comptent dans « Reçus »).
Un soin compte quelle que soit la cible (allié, mannequin de soin…) ; les dégâts qu'un joueur s'inflige lui-même ne comptent pas.
Quand le réseau perd un accusé de réception, le serveur renvoie le même message : le meter le reconnaît
(numéro de séquence Photon) et ne compte ces dégâts qu'une fois.
Les stats suivent le **nom** du joueur, pas son id, qui change à chaque zone (l'annuaire id → nom repart de zéro
à chaque zone, pour qu'un mob ne récupère pas l'id d'un joueur de la zone précédente). Le jeu présente parfois un
joueur déjà présent dans la nouvelle zone juste avant de confirmer l'arrivée : un joueur vu dans les 2 secondes
qui précèdent est gardé.

Le jeu ne donne le nom d'un joueur qu'à l'arrivée dans une zone ou quand il entre dans le champ de vision.
Les coups d'un auteur pas encore identifié sont donc **mis en attente** et lui sont rendus dès qu'il est reconnu
dans la même zone.

**Mon groupe** (activé par défaut) : seuls vos dégâts et ceux de votre groupe sont affichés, parts et totaux
calculés sur le groupe. La composition vient des événements de groupe du jeu (`PartyJoined`, `PartyPlayerJoined`,
`PartyPlayerLeft`, `PartyDisbanded`, `PartyPlayerUpdated`). Le jeu ne renvoie **pas** la liste du groupe à un
changement de zone : un groupe formé avant le lancement du meter est retrouvé grâce au loot ramassé, que le jeu
n'annonce en PvE que pour les membres du groupe (`PartyMemberSeenEvents`), sans quitter le groupe ni déco/reco.
Ces événements ne servent plus dès que le jeu a donné la liste exacte ; en ZvZ ils citent tous ceux qui pillent un
corps, alliés comme ennemis : s'ils dépassent la taille d'un groupe (20), les joueurs déduits ainsi sont retirés.
En attendant, la page principale le dit : passer sur « Tous » puis clic droit sur un joueur → « Ajouter à
mon groupe ». Seul, votre groupe, c'est vous.

## Installation

1. Installer [Npcap](https://npcap.com) en cochant « WinPcap API-compatible Mode ».
2. Télécharger `LiliumDpsMeter-win-x64.zip` depuis les Releases (ou l'artefact de la CI), puis lancer `LiliumDpsMeter.exe`.
3. Si le meter est lancé alors que vous êtes déjà en jeu (même en groupe) : **entrer ou sortir d'un bâtiment**,
   ou prendre un portail, une fois. Pas besoin de déco/reco ni de quitter le groupe ; la page principale le rappelle
   tant que ce n'est pas fait.

## Utilisation

L'appli s'ouvre sur la **page principale**. Pour jouer, passer en **mode compact** ; le bouton « Page principale »
de l'overlay y ramène. Le dernier mode utilisé est repris au lancement suivant.

| Bouton | Action |
|---|---|
| ⟲ | Nouveau combat : archive le combat en cours dans l'historique (10 derniers) et repart de zéro |
| ⧉ | Copie le classement au format Discord |
| ⤡ / ⤢ | Mode compact / retour à la page principale |
| 📌 | Compact : toujours au premier plan |
| ⚙ | Options : moi seulement, nouveau combat à chaque zone ou après 30 s de calme, opacité (compact), mode diagnostic, icônes des sorts |

Page principale : « Tableau / Graphique » au-dessus des joueurs. **Graphique** superpose une courbe par joueur
(DPS ou HPS) pour comparer le combat ; chaque joueur garde sa couleur, la vôtre est plus épaisse,
un clic sur la légende masque une courbe, le survol affiche les valeurs de chacun à cette seconde (8 courbes au plus,
les autres restent dans le tableau). Sur un long combat (raid de plusieurs heures), les courbes gardent un point par
pixel, le pic de chaque tranche, et se mettent à jour moins souvent (jusqu'à toutes les 5 s) ; le tableau reste en direct.
Toutes les courbes suivent le **temps de combat** : les pauses entre les packs (personne ne frappe depuis 5 s) sont
retirées de l'axe, et la courbe est une moyenne sur 15 s de combat. Elle ne retombe donc plus à zéro entre deux packs ;
l'axe n'est plus l'heure réelle. Les DPS du tableau restent calculés sur toute la durée du combat. En **Tableau**,
cliquer un en-tête de colonne pour trier, une ligne pour voir les sorts et la courbe (DPS et HPS) de ce joueur, un combat à gauche pour revoir un combat archivé. Le bouton image de la carte « Sorts »
(ou ⚙ → « Icônes des sorts ») affiche l'icône de chaque sort. La fame cumulée (depuis le lancement) se remet à zéro
avec le bouton ⟲ de la tuile fame (elle n'est pas effacée par « Nouveau combat »).
Un effet que le jeu ne traduit pas (`HOLYORB_EFFECT`) prend le nom de son sort suivi de « (effet) ».

**Session PvP** (bascule en haut de la page principale) : seulement les membres de votre groupe, seulement contre
des joueurs. Un soin compte s'il tombe pendant un affrontement (15 s autour de dégâts entre joueurs), pas en donjon.
Le DPS est calculé sur le temps de combat contre des joueurs, pas sur la soirée. La session ne repart de zéro qu'avec
son bouton ⟲ (ni « Nouveau combat », ni un changement de zone) ; ⧉ copie alors le résumé de la session pour Discord.
La page principale s'ouvre en 1400×860 (sans dépasser l'écran) ; une taille choisie à la main est gardée.

Pour déplacer une fenêtre, glisser sa barre de titre. Pour la redimensionner, tirer le coin inférieur droit.
Les réglages vont dans `%APPDATA%\LiliumDpsMeter\` (`settings.json`, `albion-codes.json`, `errors.log`, cache `icons\`).

## Mises à jour

Au démarrage, le meter demande à GitHub la dernière Release du dépôt. Si elle est plus récente, un bandeau
le signale sur la page principale (et une icône ⬇ en mode compact). **Mettre à jour** télécharge le zip,
vérifie son empreinte SHA-256 (publiée avec la Release), remplace l'exe et redémarre l'appli ; l'ancien exe,
mis de côté en `.old`, est supprimé au lancement suivant. Si le dossier de l'exe est protégé en écriture,
le bandeau propose de télécharger la version à la main.

⚙ → « Vérifier les mises à jour au démarrage » coupe cette requête ; « Rechercher une mise à jour maintenant »
la lance à la demande. L'exe n'a pas besoin de .NET installé (publication autonome) ; seul **Npcap** est requis.

## Après un patch du jeu : `albion-codes.json`

Albion renumérote parfois ses codes d'événements. Ils ne sont pas compilés en dur : ils vivent dans
`%APPDATA%\LiliumDpsMeter\albion-codes.json`, créé au premier lancement avec les valeurs par défaut.
Les valeurs livrées sont un point de départ et doivent être **vérifiées en jeu**.

Si le meter n'affiche plus rien :

1. ⚙ → **Mode diagnostic** : tous les événements reçus, ainsi que les opérations (`request` du client, `response`
   du serveur : craft, achats…), sont écrits dans `diagnostic.log` (remis à zéro à chaque activation).
2. Frapper un mannequin d'entraînement, puis chercher dans le journal l'événement qui porte un float négatif
   correspondant aux dégâts. Il donne le code (`HealthUpdateEvent`) et les index de paramètres (`HealthUpdate`).
3. Corriger `albion-codes.json`, puis relancer l'appli.

Mêmes vérifications pour :

- **Sorts** (`HealthUpdate.SpellIndex`, 7 par défaut) : lancer 2 ou 3 sorts connus sur un mannequin ; la page principale
  doit afficher leurs noms. Un sort affiché « Sort #n » est absent du catalogue, « Attaque auto » = coups sans sort (attaques automatiques).
- **Fame** (`UpdateFameEvent`, 82 par défaut, et `Fame` : `FameGained` = gain primes comprises, `TotalFame`,
  `Scale` = 10000 car le jeu envoie la fame en virgule fixe) : tuer un mob et comparer avec le gain affiché en jeu ;
  la fame totale (`TotalFame`) doit augmenter exactement du gain. Origine : la fame PvE porte sa fame de base
  (`BaseFame`, 3) et ses primes ; sans elle, c'est de la kill fame, sauf si un objet fabriqué à votre nom arrive
  dans les 2 s (`NewItemEvent`, 30, artisan en `NewItem.CrafterName`, 6) : c'est alors un craft. Une fame annoncée
  sans le drapeau `EarnedFlag` (5), ou qui n'augmente pas la fame totale, n'est pas comptée (vu en début de session
  de raid : 200 000 et 50 000 qui ne sont pas de la fame gagnée).
- **Groupe** (`PartyJoinedEvent` 230, `PartyDisbandedEvent` 231, `PartyPlayerJoinedEvent` 232, `PartyPlayerLeftEvent` 234,
  `PartyPlayerUpdatedEvent` 239, `PartyMemberSeenEvents` [278], index dans `Party`) : inviter puis exclure quelqu'un,
  la colonne « groupe » doit suivre ; lancer le meter déjà en groupe, les membres doivent apparaître en quelques secondes.
- **Kills** (`KillEvent`, 164 par défaut, index dans `Kill` : `VictimName` 2, `VictimGuild` 3, `KillerName` 10,
  `KillerGuild` 11) : une mort en PvP doit apparaître dans le fil de la session PvP.
- **Guilde du joueur local** (`Join.Guild`, 58) : votre guilde doit s'afficher dans la colonne Guilde.

`albion-codes.json` porte une `Revision` : quand une nouvelle version de l'appli change les valeurs par défaut, un
fichier plus ancien est remplacé au lancement (l'ancien est gardé en `albion-codes.json.bak`, à recopier si vous
l'aviez modifié).

### Noms des sorts : `spells.json`

Les noms (français, sinon anglais) sont embarqués dans l'exe, générés depuis les fichiers du jeu extraits par
[ao-bin-dumps](https://github.com/ao-data/ao-bin-dumps) (`spells.xml` + `localization.xml`). L'index envoyé par le jeu
est la position du sort dans `spells.xml`, tous types confondus, un sort canalisé (`<channelingspell>`) comptant pour
deux (sinon les noms se décalent au fil du fichier). Après un patch :

```
dotnet run --project tools/SpellsGen     # régénère src/AlbionDpsMeter.App/Data/spells.json
```

Sans attendre une nouvelle version, on peut aussi copier un `spells.json` régénéré dans `%APPDATA%\LiliumDpsMeter\` :
il remplace celui de l'exe.

## Développement

```
dotnet test                     # tests de la logique (tourne aussi sous Linux/macOS)
dotnet run --project src/AlbionDpsMeter.App   # Windows uniquement
```

| Projet | Rôle |
|---|---|
| `src/AlbionDpsMeter.Core` | Pur, sans dépendance : décodage Photon Protocol18, le format actuel du jeu (Protocol16 conservé en option), fragments compris, routage Albion, agrégation, mise en forme |
| `src/AlbionDpsMeter.Capture` | Capture réseau (SharpPcap + PacketDotNet) → parseur |
| `src/AlbionDpsMeter.App` | WPF : page principale (`MainWindow`) et overlay compact (`CompactWindow`), courbe `Controls/TimelineChart`, thème `Themes/Lilium.xaml` (jetons de `lilium-site/frontend/src/styles.scss`), `Data/spells.json` embarqué |
| `tools/SpellsGen` | Régénère `Data/spells.json` depuis ao-bin-dumps |
| `tests/AlbionDpsMeter.Core.Tests` | xUnit : vrais paquets Photon fabriqués octet par octet (`PhotonBuilder`) |

La CI (`.github/workflows/ci.yml`, Windows) lance les tests et publie un exe autonome win-x64.
Pour une release, pousser un tag `vX.Y.Z` : la CI publie l'exe **avec la version du tag** (c'est elle que la mise
à jour compare) et crée la Release GitHub avec le zip et son empreinte `.sha256`. Sans `.sha256`, l'appli refuse
d'installer. Pour tester une mise à jour en local : `LILIUM_UPDATE_URL` = URL d'un JSON au format de l'API GitHub.
