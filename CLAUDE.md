# AlbionDpsMeter

DPS meter Albion Online, client lourd WPF (.NET 8) au thème Lilium. Capture passive (Npcap) : rien d'injecté ni d'envoyé, pas de lecture mémoire.

## Carte
- `src/AlbionDpsMeter.Core` — logique pure, sans dépendance : `Photon/` (Protocol18 = format actuel d'Albion, Protocol16 en option ; parseur de paquets + fragments), `Albion/` (`AlbionCodes` = codes JSON modifiables, `AlbionMessageRouter`, `EventDump`), `Meter/` (`DamageMeter` thread-safe, `MeterFormat`)
- `src/AlbionDpsMeter.Capture` — SharpPcap/PacketDotNet → `PhotonPacketParser`
- `src/AlbionDpsMeter.App` — WPF (MVVM maison, `ViewModels/`) : `MainWindow` = page principale (`DetailViewModel`), `CompactWindow` = overlay en jeu, bascule dans `App.xaml.cs` ; réglages `%APPDATA%\LiliumDpsMeter` ; `Services/IconCache` = icônes de sorts (render.albiononline.com, option activée par défaut, URL dans `Core/Albion/IconUrls`) ; `AppSettings.Migrate` = migrations des réglages par `SettingsVersion`
- `Core/Meter/PvpSession` = session PvP du groupe (joueur contre joueur, kills), alimentée par `DamageMeter` sous son verrou
- `src/AlbionDpsMeter.App/Data/spells.json` — généré par `tools/SpellsGen` (ne pas éditer ni relire en entier, ~1 Mo)
- `tests/AlbionDpsMeter.Core.Tests` — xUnit ; `PhotonBuilder` fabrique de vrais paquets

## Règles
- Codes d'événements Albion = `AlbionCodes` (défauts) + `albion-codes.json` côté utilisateur, jamais en dur ailleurs.
- Couleurs = uniquement les ressources de `Themes/Lilium.xaml`, copies des jetons de `lilium-site/frontend/src/styles.scss`. Changer le site → recopier ici.
- Pas de `--` dans les commentaires XAML (XML invalide).
- Toute logique non triviale va dans Core et est testée (`dotnet test`, aussi sous Linux) ; l'App ne compile que sous Windows ou avec le SDK Microsoft complet (la CI Windows le vérifie).
- L'App n'est **pas** dans `AlbionDpsMeter.sln` : après un changement dans l'App, `dotnet build src/AlbionDpsMeter.App` avant de pousser (sinon rien ne la compile en local).
- Test rouge après un changement voulu : corriger l'assertion, jamais supprimer le test.
- README à jour si visible (options, fichiers, installation).
