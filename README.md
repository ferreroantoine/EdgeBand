<p align="center"><img src="assets/EdgeBand-256.png" width="96" alt=""></p>

# EdgeBand

Réserve une bande verticale à **gauche** d'un écran (360 px par défaut) via le mécanisme
AppBar de Windows, celui de la barre des tâches. Windows réduit la « zone de travail » de
l'écran : fenêtres maximisées, Win+flèches, FancyZones et nouvelles fenêtres s'arrêtent au
bord de la bande. La résolution reste 2560×1440 et il n'y a pas de faux écran.

La bande est noire (mode 1) ou affiche un petit tableau de bord CPU / GPU / RAM (mode 2).

**La souris ne peut pas entrer dans la bande** (option `BlockMouse`, activée par défaut) :
- si un écran se trouve de l'autre côté de la bande, le curseur la **traverse** : il saute
  directement d'un côté à l'autre, comme si les deux écrans se touchaient ;
- s'il n'y a rien de l'autre côté, le curseur **bloque** au bord de la bande.
- Depuis la barre des tâches, en dessous, on ne peut pas remonter dans la bande.
- La barrière se coupe quand une app passe en plein écran (jeux, vidéos).

## Installer

Télécharge la dernière version sur la page
[**Releases**](https://github.com/ferreroantoine/EdgeBand/releases/latest) :

- **`EdgeBand-Setup-x.y.z.exe`** (recommandé) : installe sans droits admin dans
  `%LOCALAPPDATA%\Programs\EdgeBand`, ajoute un raccourci au menu Démarrer et propose le
  démarrage avec Windows. La désinstallation (Paramètres > Applications) ferme l'app et
  restaure la zone de travail.
- **`EdgeBand-x.y.z-portable.zip`** : un seul `.exe` autonome, à lancer d'où tu veux.

Aucun runtime .NET requis. L'exe n'est pas signé : au premier lancement, SmartScreen peut
demander « Informations complémentaires » puis « Exécuter quand même ».

## Utiliser

Une icône apparaît dans la zone de notification, un écran avec le bord gauche plein. Elle
s'affiche en blanc ou en noir selon le thème de la barre des tâches.

**Clic gauche : panneau de réglages rapides**, dans l'esprit de Twinkle Tray. Les réglages
s'appliquent en direct :

<p align="center"><img src="assets/flyout.png" width="300" alt="Panneau de réglages EdgeBand"></p>

- interrupteur général (bande active ou en pause) ;
- **largeur** au curseur. Dans la case, tape une valeur ou utilise les flèches ↑ / ↓
  (±1 px, ou ±10 avec Maj) ;
- **écran** : Automatique ou un écran précis ;
- bloquer la souris, tableau de bord, démarrer avec Windows ;
- accès au fichier de configuration et bouton Quitter.

Relancer EdgeBand depuis le menu Démarrer alors qu'il tourne déjà ouvre aussi le panneau.

**Clic droit** : le menu complet (largeurs prédéfinies, choix de l'écran, rechargement de la
configuration…).

## Configuration

Fichier : `%APPDATA%\EdgeBand\config.json`, créé au premier lancement. Pour un usage
portable, place un `EdgeBand.json` à côté de l'exe : il sera prioritaire.

```json
{
  "Enabled": true,       // false = bande en pause
  "Width": 360,          // largeur en pixels PHYSIQUES (exacte quelle que soit la mise à l'échelle)
  "Monitor": "auto",     // "auto" | 1, 2… (n de \\.\DISPLAYn) | "\\\\.\\DISPLAY1" | nom du moniteur, ex. "H32S17"
  "ShowDashboard": false,
  "BlockMouse": true,    // souris interdite dans la bande (traverse vers l'écran voisin, sinon bloque)
  "RefreshMs": 1000
}
```

`"auto"` choisit l'écran 2560×1440. S'il y en a plusieurs, il prend le plus grand
physiquement (taille EDID). Sur ce PC, c'est le **H32S17 (DISPLAY1)**.

Options de ligne de commande (elles sont enregistrées dans la config) :

```
EdgeBand.exe --width 360 --monitor H32S17 --dashboard | --black
EdgeBand.exe --config D:\autre.json
EdgeBand.exe --list-screens   # liste des écrans détectés et celui choisi par "auto"
EdgeBand.exe --settings       # ouvre le panneau de l'instance en cours
EdgeBand.exe --quit           # ferme proprement l'instance en cours
EdgeBand.exe --reset          # retire une bande restée bloquée (cas extrême)
```

## Robustesse

- **Fermeture propre** (menu, `--quit`, fermeture de session) : `ABM_REMOVE`, la zone de
  travail est restaurée.
- **Plantage ou « Fin de tâche »** : un petit processus chien de garde (`EdgeBand.exe --watchdog`,
  environ 9 Mo) attend la fin de l'app puis retire la bande. Testé : la zone de travail
  revient en moins d'une seconde.
- Si le chien de garde a lui aussi été tué, le lancement suivant retire la bande orpheline.
  `--reset` fait la même chose à la main.
- Redémarrage d'Explorer (`TaskbarCreated`), changement de résolution, de mise à l'échelle,
  branchement ou débranchement d'écran : la bande se repositionne. Si l'écran cible
  disparaît, la bande se retire, puis revient avec l'écran.
- La bande est absente d'Alt+Tab, ne prend jamais le focus et ne se laisse pas déplacer.
  Quand une app passe en plein écran, elle cesse d'être « toujours visible ».

## Tableau de bord (mode 2)

Il utilise LibreHardwareMonitorLib 0.9.6 et ne charge les capteurs que lorsqu'il est affiché.
Une fois l'app repassée en noir, ils sont libérés.

- **Sans droits admin** : charge CPU, fréquence CPU (compteurs Windows), tout le GPU RX 9070 XT
  (charge, températures cœur et point chaud, VRAM, fréquence, puissance, ventilateur) et la RAM.
- **Température et puissance CPU** : le Ryzen ne les expose que via un pilote noyau, accessible
  en admin uniquement. Sans admin, la ligne affiche « n/d (admin) ». Pour les avoir, lance
  EdgeBand en administrateur, par exemple via le Planificateur de tâches, déclencheur
  « À l'ouverture de session », option « Exécuter avec les autorisations maximales ».

## Limites connues

- La barre des tâches Windows 11 reste sur toute la largeur en bas. La bande s'arrête
  au-dessus d'elle.
- Les jeux et vidéos en plein écran ignorent la zone réservée et couvrent toute la dalle.
- Une fenêtre non maximisée peut toujours être glissée à la main par-dessus la bande.
  Seuls le maximisé et l'aimantation respectent la zone réservée.
- Barrière souris : quand une fenêtre lancée en administrateur (Gestionnaire des tâches…) a
  le focus, Windows ne transmet pas la souris à une app non admin. La barrière est alors
  inopérante jusqu'à ce que le focus revienne ailleurs.
- RAM : environ 100 Mo pour l'app (WPF autonome), plus environ 9 Mo pour le chien de garde.

## Compiler

Il faut le SDK .NET 8, plus [Inno Setup 6](https://jrsoftware.org/isinfo.php) pour l'installeur.

```powershell
dotnet publish EdgeBand -c Release -o publish
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" /DAppVersion=1.0.0 installer\EdgeBand.iss
```

Résultats :
- `publish\EdgeBand.exe` : single-file, self-contained, win-x64, environ 145 Mo. Il n'est pas
  compressé exprès : compressé, il pèse 65 Mo mais consomme deux fois plus de RAM.
- `dist\EdgeBand-Setup-1.0.0.exe` : environ 46 Mo, compressé en LZMA2.

**Releases automatiques** : GitHub Actions ([`.github/workflows/build.yml`](.github/workflows/build.yml))
compile l'exe et l'installeur à chaque push. Pousser un tag `vX.Y.Z` publie une release
avec l'installeur et le zip portable :

```powershell
git tag v1.0.1; git push origin v1.0.1
```

L'icône est générée par [`tools/make-icon.ps1`](tools/make-icon.ps1).

> Attention : n'exécute pas l'exe de `bin\…` si le projet est dans un dossier très profond.
> Au-delà de 260 caractères de chemin, WPF ne charge pas sa DLL native. L'exe publié n'a pas
> ce problème.

## Structure

| Fichier | Rôle |
|---|---|
| `BandWindow.cs` | fenêtre WPF + AppBar (`ABM_NEW / QUERYPOS / SETPOS / REMOVE`, notifications, DPI) |
| `Monitors.cs` | énumération des écrans en pixels physiques, noms EDID, résolution de `Monitor` |
| `MouseBarrier.cs` | hook souris bas niveau : blocage ou traversée de la bande |
| `Cleanup.cs` | chien de garde et nettoyage d'une bande orpheline |
| `TrayIcon.cs` | icône de notification (glyphe adaptatif) et menu clic droit |
| `FlyoutWindow.xaml(.cs)`, `Theme.cs` | panneau de réglages rapides (Windows 11, acrylique, clair / sombre) |
| `installer/EdgeBand.iss` | installeur Inno Setup (par utilisateur, sans admin) |
| `Dashboard.cs`, `Sensors.cs` | tableau de bord et lecture des capteurs |
| `Config.cs`, `Autostart.cs`, `Program.cs`, `App.cs` | config JSON, démarrage auto, arguments |
| `app.manifest` | PerMonitorV2, `asInvoker` (pas d'admin) |

Composant tiers : [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor)
(MPL-2.0), pour le tableau de bord.
