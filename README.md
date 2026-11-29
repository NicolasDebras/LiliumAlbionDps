# Lilium DPS Meter

DPS meter pour **Albion Online** : une petite fenêtre (client lourd Windows, WPF / .NET 8) au thème Lilium
(noir & lilas, comme le site), affichée par-dessus le jeu. Elle classe les joueurs par dégâts ou par soins,
avec le DPS/HPS et la part de chacun, et copie un résumé à coller sur Discord.

## Fonctionnement

Le meter **écoute passivement** le trafic UDP du jeu (protocole Photon, ports 5055/5056) avec Npcap,
comme les outils de stats tolérés par Sandbox Interactive. Il ne lit pas la mémoire du jeu,
n'injecte rien, ne modifie rien et n'envoie rien.

- `HealthUpdate` / `HealthUpdates` : variation de vie d'une cible et auteur. Négative : dégâts, positive : soin.
- `NewCharacter` : associe les ids d'objets aux noms des joueurs visibles.
- Réponse `Join` (changement de zone) : identifie le joueur local, mis en avant dans le classement.

Seuls les auteurs connus comme **joueurs** sont comptés : les mobs ne figurent pas au classement.
Un soin compte quelle que soit la cible (allié, mannequin de soin…) ; les dégâts qu'un joueur s'inflige lui-même ne comptent pas.
Les stats suivent le **nom** du joueur, pas son id, qui change à chaque zone.

## Installation

1. Installer [Npcap](https://npcap.com) en cochant « WinPcap API-compatible Mode ».
2. Télécharger `LiliumDpsMeter-win-x64.zip` depuis les Releases (ou l'artefact de la CI), puis lancer `LiliumDpsMeter.exe`.
3. **Changer de zone une fois** en jeu pour que le meter vous identifie.

## Utilisation

| Bouton | Action |
|---|---|
| ⟲ | Nouveau combat (remise à zéro) |
| ⧉ | Copie le classement au format Discord |
| 📌 | Toujours au premier plan |
| ⚙ | Options : moi seulement, nouveau combat à chaque zone ou après 30 s de calme, opacité, mode diagnostic |

Pour déplacer la fenêtre, glisser la barre de titre. Pour la redimensionner, tirer le coin inférieur droit.
Les réglages vont dans `%APPDATA%\LiliumDpsMeter\` (`settings.json`, `albion-codes.json`, `errors.log`).

## Après un patch du jeu : `albion-codes.json`

Albion renumérote parfois ses codes d'événements. Ils ne sont pas compilés en dur : ils vivent dans
`%APPDATA%\LiliumDpsMeter\albion-codes.json`, créé au premier lancement avec les valeurs par défaut.
Les valeurs livrées sont un point de départ et doivent être **vérifiées en jeu**.

Si le meter n'affiche plus rien :

1. ⚙ → **Mode diagnostic** : tous les événements reçus sont écrits dans `diagnostic.log`.
2. Frapper un mannequin d'entraînement, puis chercher dans le journal l'événement qui porte un float négatif
   correspondant aux dégâts. Il donne le code (`HealthUpdateEvent`) et les index de paramètres (`HealthUpdate`).
3. Corriger `albion-codes.json`, puis relancer l'appli.

## Développement

```
dotnet test                     # tests de la logique (tourne aussi sous Linux/macOS)
dotnet run --project src/AlbionDpsMeter.App   # Windows uniquement
```

| Projet | Rôle |
|---|---|
| `src/AlbionDpsMeter.Core` | Pur, sans dépendance : décodage Photon Protocol18, le format actuel du jeu (Protocol16 conservé en option), fragments compris, routage Albion, agrégation, mise en forme |
| `src/AlbionDpsMeter.Capture` | Capture réseau (SharpPcap + PacketDotNet) → parseur |
| `src/AlbionDpsMeter.App` | Overlay WPF, thème `Themes/Lilium.xaml` (jetons de `lilium-site/frontend/src/styles.scss`) |
| `tests/AlbionDpsMeter.Core.Tests` | xUnit : vrais paquets Photon fabriqués octet par octet (`PhotonBuilder`) |

La CI (`.github/workflows/ci.yml`, Windows) lance les tests et publie un exe autonome win-x64.
Pour une release, pousser un tag `vX.Y.Z` : la CI crée la Release GitHub avec le zip.
