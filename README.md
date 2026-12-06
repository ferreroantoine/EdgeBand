<p align="center"><img src="assets/EdgeBand-256.png" width="96" alt=""></p>

# EdgeBand

Réserve des **bandes sur les bords d'un écran** Windows : à gauche, en haut, à droite et/ou en
bas, chacune avec son épaisseur en pixels. Windows considère ces zones comme occupées, comme
pour la barre des tâches. Les fenêtres maximisées, Win+flèches, FancyZones et les nouvelles
fenêtres s'arrêtent au bord des bandes. La résolution ne change pas et il n'y a pas de faux écran.

À l'origine, EdgeBand sert à condamner le bord gauche d'un écran 32" défectueux. Il convient à
tout bord inutilisable : dalle abîmée, pixels morts, bordure courbe, zone masquée par un
cadre, etc.

<p align="center"><img src="assets/settings.png" width="560" alt="Fenêtre Paramètres d'EdgeBand"></p>

## Fonctions

- **Quatre bandes combinables** (gauche, haut, droite, bas), chacune avec son épaisseur en
  pixels réels de l'écran, exacte quelle que soit la mise à l'échelle (PerMonitorV2). C'est
  la largeur pour une bande verticale, la hauteur pour une bande horizontale.
- **Recouvrir la barre des tâches** (option) : les bandes descendent par-dessus la barre des
  tâches au lieu de s'arrêter au-dessus. Une bande placée du même côté que la barre la remplace
  entièrement. La bande reste devant la barre, mais derrière le menu Démarrer et les panneaux
  Windows.
- **Souris bloquée** (option, activée par défaut) : le curseur ne peut pas entrer dans une
  bande. S'il y a un écran de l'autre côté de la bande, il la **traverse** (il saute d'un côté
  à l'autre, comme si les écrans se touchaient). Sinon il **bloque** au bord.
- **Widgets dans chaque bande** : noir uni, ou une liste de widgets que tu choisis et ordonnes
  (Paramètres > bande > Widgets). Chaque widget est détaillé dans une bande verticale et tient
  sur une ligne compacte dans une bande horizontale :
  - **Horloge** : heure (secondes en option) et date.
  - **Processeur**, **Carte graphique**, **Mémoire** : charge avec graphe, températures, fréquences,
    VRAM, puissance, ventilateur.
  - **Réseau** : débit montant / descendant avec graphe, connexion, adresse IP locale.
  - **Disques** : débit lecture / écriture, espace libre par lecteur (orange au-delà de 85 %).
  - **Lecture en cours** : pochette, titre, artiste, application et progression (Spotify,
    navigateurs, lecteurs vidéo… via les contrôles média de Windows).
  - **Météo** : température, ressenti, min / max, vent, humidité et 5 prochaines heures
    ([Open-Meteo](https://open-meteo.com), gratuit, sans compte).
- **Vraie application** : une fenêtre Paramètres avec aperçu de l'écran, un panneau rapide
  façon Twinkle Tray dans la zone de notification, le démarrage avec Windows, un installeur et
  une désinstallation propre.
- **Robuste** : la zone de travail est restaurée même après un plantage ou une « Fin de tâche ».
  Les bandes se replacent après un changement de résolution, de mise à l'échelle, d'écran, ou
  un redémarrage d'Explorer.

## Installer

Télécharge la dernière version sur la page
[**Releases**](https://github.com/ferreroantoine/EdgeBand/releases/latest) :

- **`EdgeBand-Setup-x.y.z.exe`** (recommandé) : installe sans droits admin dans
  `%LOCALAPPDATA%\Programs\EdgeBand`, ajoute un raccourci au menu Démarrer et propose le
  démarrage avec Windows. La désinstallation (Paramètres > Applications) ferme l'app et
  restaure la zone de travail.
- **`EdgeBand-x.y.z-portable.zip`** : un seul `.exe` autonome, à lancer d'où tu veux.

Windows 10 1809+ / Windows 11, x64, aucun runtime .NET requis. L'exe n'est pas signé : au
premier lancement, SmartScreen peut demander « Informations complémentaires » puis
« Exécuter quand même ».

## Utiliser

- **Menu Démarrer > EdgeBand** : ouvre la fenêtre **Paramètres**. Si EdgeBand tourne déjà, il
  ouvre la même fenêtre. La fermer laisse EdgeBand tourner dans la zone de notification.
- **Clic gauche sur l'icône** de la zone de notification : le **panneau rapide**, avec les
  bords à activer, un curseur par bande, l'écran, le recouvrement de la barre des tâches et la
  souris.
- **Clic droit sur l'icône** : le menu (bords, options, écran, démarrage avec Windows, Quitter).
- Au démarrage avec Windows, EdgeBand se lance discrètement (`--background`).

<p align="center"><img src="assets/flyout.png" width="300" alt="Panneau rapide"></p>

Pour régler une épaisseur au pixel près, tape la valeur dans la case ou utilise les flèches
↑ / ↓ (±1 px, ou ±10 avec Maj). Les changements s'appliquent en direct.

## Configuration

Fichier : `%APPDATA%\EdgeBand\config.json`. Pour un usage portable, place un `EdgeBand.json` à
côté de l'exe : il sera prioritaire. Une configuration v1 est migrée automatiquement.

```json
{
  "Enabled": true,            // interrupteur général
  "Monitor": "auto",          // "auto" | 1, 2… (n de \\.\DISPLAYn) | "\\\\.\\DISPLAY1" | nom, ex. "H32S17"
  "Bands": {
    "Left":   { "Enabled": true,  "Size": 360, "Widgets": ["clock", "cpu", "gpu", "ram"] },
    "Top":    { "Enabled": false, "Size": 48,  "Widgets": [] },        // [] = noir uni
    "Right":  { "Enabled": false, "Size": 360, "Widgets": [] },
    "Bottom": { "Enabled": false, "Size": 48,  "Widgets": ["media", "weather"] }
  },
  "WidgetSettings": {
    "ClockSeconds": true,     // horloge : secondes
    "WeatherCity": "Lyon"     // météo : ville (coordonnées ajoutées automatiquement)
  },
  "CoverTaskbar": false,      // les bandes passent par-dessus la barre des tâches
  "BlockMouse": true,         // souris interdite dans les bandes
  "RefreshMs": 1000           // rafraîchissement du tableau de bord
}
```

Widgets disponibles : `clock`, `cpu`, `gpu`, `ram`, `network`, `disks`, `media`, `weather`.
Une configuration 2.0 (`"Dashboard": true`) devient `["cpu", "gpu", "ram"]`.

`"auto"` choisit l'écran 2560×1440. S'il y en a plusieurs, il prend le plus grand
physiquement (taille EDID).

Ligne de commande :

```
EdgeBand.exe --left 360 --top 48     # active ces bandes (0 = désactive), aussi --right / --bottom
EdgeBand.exe --monitor H32S17 --cover-taskbar on
EdgeBand.exe --background            # démarre sans ouvrir la fenêtre Paramètres
EdgeBand.exe --flyout                # ouvre le panneau rapide de l'instance en cours
EdgeBand.exe --list-screens          # écrans détectés, barre des tâches, choix de "auto"
EdgeBand.exe --quit                  # ferme proprement l'instance en cours
EdgeBand.exe --reset                 # retire des bandes restées bloquées (cas extrême)
EdgeBand.exe --config D:\autre.json
```

## Comment ça marche

Chaque bande est une fenêtre enregistrée comme **AppBar** (`SHAppBarMessage`), le mécanisme de
la barre des tâches. `ABM_QUERYPOS` / `ABM_SETPOS` réservent l'épaisseur sur le bord voulu et
Windows réduit la zone de travail. La réservation et la position de la fenêtre sont gérées
séparément. C'est ce qui permet de recouvrir la barre des tâches tout en ne réservant que le
supplément.

- **Disposition** : les bandes haut et bas prennent toute la largeur, les bandes gauche et
  droite se placent entre les deux.
- **Plantage ou « Fin de tâche »** : un petit processus chien de garde (`--watchdog`, environ
  9 Mo) retire les bandes dès que l'app s'arrête. Le lancement suivant nettoie aussi
  d'éventuelles bandes orphelines.
- **Souris** : un hook souris bas niveau, sur un thread dédié, redirige le curseur.
- **Plein écran** : quand une app passe en plein écran (jeux, vidéos), les bandes cessent
  d'être au premier plan et la souris est libérée.

## Widgets

Chaque source de données (capteurs, réseau, disques, média, météo) n'est lue que si au moins un
widget affiché l'utilise, et elle est partagée entre les bandes. Processeur / carte graphique /
mémoire utilisent LibreHardwareMonitorLib.

- **Météo** : seul le nom de la ville (une fois), puis ses coordonnées (toutes les 15 min), sont
  envoyés à Open-Meteo. Hors ligne, la dernière prévision reste affichée.
- **Lecture en cours** : en lecture seule pour l'instant (la souris n'entre pas dans les bandes).

- **Sans droits admin** : charge et fréquence CPU, tout le GPU (charge, températures cœur et
  point chaud, VRAM, fréquence, puissance, ventilateur) et la RAM.
- **Température et puissance CPU** : elles passent par un pilote noyau, accessible en admin
  uniquement. Sans admin, la ligne affiche « n/d (admin) ».

## Limites connues

- **Windows 11 ne permet pas de rétrécir la barre des tâches** : elle prend toujours toute la
  largeur de l'écran. EdgeBand peut la **recouvrir**, pas la redimensionner. Si les icônes de
  ta barre sont alignées à gauche, une bande gauche qui recouvre la barre cache le bouton
  Démarrer. Dans ce cas, garde-les centrées ou laisse le recouvrement désactivé.
- Les jeux et vidéos en plein écran ignorent les zones réservées.
- Une fenêtre non maximisée peut être glissée à la main par-dessus une bande. Seuls le
  maximisé et l'aimantation respectent les zones.
- Quand une fenêtre lancée en administrateur a le focus (Gestionnaire des tâches, PowerToys…),
  Windows ne transmet pas la souris à une app non admin. La barrière est alors inopérante
  jusqu'à ce que le focus revienne ailleurs.
- RAM : environ 100 Mo (WPF autonome), plus environ 9 Mo pour le chien de garde.

## Compiler

Il faut le SDK .NET 8, plus [Inno Setup 6](https://jrsoftware.org/isinfo.php) pour l'installeur.

```powershell
dotnet publish EdgeBand -c Release -o publish
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" /DAppVersion=2.1.0 installer\EdgeBand.iss
```

Résultats :
- `publish\EdgeBand.exe` : single-file, self-contained, win-x64, environ 170 Mo. Il n'est pas
  compressé exprès, pour consommer deux fois moins de RAM.
- `dist\EdgeBand-Setup-2.1.0.exe` : environ 46 Mo.

**Releases automatiques** : GitHub Actions ([`.github/workflows/build.yml`](.github/workflows/build.yml))
compile l'exe et l'installeur à chaque push. Pousser un tag `vX.Y.Z` publie la release :

```powershell
git tag v2.1.1; git push origin v2.1.1
```

> N'exécute pas l'exe de `bin\…` si le projet est dans un dossier très profond. Au-delà de
> 260 caractères de chemin, WPF ne charge pas sa DLL native. L'exe publié n'a pas ce problème.

## Structure

| Fichier | Rôle |
|---|---|
| `BandManager.cs` | chef d'orchestre : placement, écrans, recouvrement, barrière souris |
| `Layout.cs` | détection de la barre des tâches et calcul des rectangles des bandes |
| `BandWindow.cs` | une bande : fenêtre WPF + AppBar (réservation et position séparées) |
| `MouseBarrier.cs` | hook souris bas niveau : blocage ou traversée, pour les 4 bords |
| `Monitors.cs` | écrans en pixels physiques, noms EDID, résolution de `Monitor` |
| `Cleanup.cs` | chien de garde et nettoyage des bandes orphelines |
| `SettingsWindow.xaml`, `FlyoutWindow.xaml`, `UiParts.cs`, `Styles.xaml`, `Theme.cs` | interface Windows 11 (Mica, acrylique, clair / sombre) |
| `TrayIcon.cs` | icône de notification (glyphe adaptatif) et menu |
| `Widgets/Widget.cs` | base des widgets, catalogue, `WidgetHost` (contenu d'une bande) |
| `Widgets/*Widget.cs`, `Widgets/Parts.cs` | les widgets et leurs éléments communs (lignes, barres, graphes) |
| `SensorHub.cs`, `Sensors.cs` | sources de données partagées (`DataHub`) et capteurs matériels |
| `UiWidgets.cs` | éditeur de la liste de widgets dans les Paramètres |
| `Config.cs`, `Autostart.cs`, `Program.cs`, `App.cs` | configuration, démarrage auto, ligne de commande |
| `installer/EdgeBand.iss` | installeur Inno Setup (par utilisateur, sans admin) |

Composant tiers : [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor)
(MPL-2.0), pour le tableau de bord.
