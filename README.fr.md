<div align="center">

<img src="docs/branding/snaplume.svg" alt="Logo de Snaplume" width="112" height="112" />

# Snaplume

**Captures d'écran, annotations et enregistrement vidéo pour Windows et Linux, libres et gratuits. 100 % hors ligne.**

[![Licence : MIT](https://img.shields.io/badge/licence-MIT-7C3AED)](LICENSE)
[![Plateforme : Windows 10 | 11 · Linux](https://img.shields.io/badge/plateforme-Windows%2010%20%7C%2011%20%C2%B7%20Linux-2563EB)](#télécharger)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/)
[![Dernière version](https://img.shields.io/github/v/release/MrDDream/Snaplume?sort=semver&label=version&color=16A34A)](https://github.com/MrDDream/Snaplume/releases/latest)
[![Langues : 6](https://img.shields.io/badge/langues-6-F59E0B)](#langues-et-thèmes)

[English](README.md) | Français

[**Télécharger**](https://mrddream.github.io/Snaplume/fr/#download) · [Site web](https://mrddream.github.io/Snaplume/fr/) · [Fonctionnalités](#fonctionnalités) · [Raccourcis](#raccourcis-par-défaut) · [Compiler](#compiler-depuis-les-sources)

<img src="docs/assets/hero.svg" alt="L'éditeur de Snaplume avec une capture annotée, et devant lui le panneau sombre « Mes captures »" width="100%" />

</div>

## Pourquoi Snaplume

- **Une seule petite application pour tout faire.** Capturer, annoter, enregistrer, ranger et partager sans jongler entre trois outils, sous Windows et Linux.
- **Rapide par défaut.** Appuyez sur <kbd>Impr. écran</kbd>, cliquez sur une fenêtre ou tracez une zone : la capture est déjà enregistrée, nommée et dans votre galerie.
- **Des annotations qui restent modifiables.** Rouvrez une capture le lendemain pour déplacer une flèche, corriger une faute ou renuméroter des étapes.
- **Respect de la vie privée.** Pas de compte, pas de cloud, pas de télémétrie, pas de publicité. Vos captures ne quittent jamais votre PC.
- **Gratuit, pour toujours.** Sous licence MIT, développé en C# / .NET 10 / Avalonia.

## Fonctionnalités

### Capture

- **Sélection intelligente** : le curseur devient un viseur, les fenêtres et éléments (boutons, panneaux, menus…) survolés sont détectés. Glissez pour une zone libre, cliquez pour l'élément survolé, tournez la molette pour passer à l'élément parent.
- **Loupe** avec coordonnées et couleur du pixel (`#RRGGBB`) ; les flèches du clavier déplacent le viseur au pixel près pour une sélection exacte.
- **Écran entier, tous les écrans, fenêtre active** et **répétition de la dernière zone** d'une seule touche.
- **Retardateur** (de 1 à 15 s depuis les menus, plus le délai du raccourci, réglé dans les Paramètres) pour capturer menus contextuels et info-bulles.
- **Ratio et taille fixe** : pendant la sélection, <kbd>R</kbd> passe de libre à 16:9, 4:3, 1:1 et **vos propres ratios** (Paramètres › Capture) ; <kbd>S</kbd> puis une taille comme `800x600` donne un cadre de cette taille qui suit la souris. Le dernier choix est mémorisé.
- **Captures à intervalle** : une capture toutes les N secondes, M fois (la zone n'est choisie qu'une fois), depuis l'icône de notification, un raccourci ou `--interval N --count M`.
- **Presse-papiers seul** (option) : les captures sont copiées, pas enregistrées ; la notification propose quand même de les enregistrer, les épingler ou les modifier.
- **Capture défilante** : Snaplume fait défiler la fenêtre et assemble une seule grande image.
- **Capture de texte (OCR)** : sélectionnez une zone, son texte part dans le presse-papiers, grâce au moteur OCR de Windows (Tesseract sous Linux), hors ligne.
- **Lecture de QR codes et de codes-barres**, hors ligne, depuis l'écran ou une capture.
- **Pipette d'écran** : cliquez sur un pixel pour copier sa couleur en HEX, RVB ou TSL.
- **Épingler à l'écran** : une capture reste au-dessus de toutes les fenêtres, sans cadre. Glissez-la pour la déplacer, molette pour zoomer (de 10 à 400 %), <kbd>Ctrl</kbd>+molette pour changer son opacité, double-clic pour la modifier.
- **Notification après une capture** avec des boutons pour copier, épingler ou ouvrir le dossier (sous Linux si le serveur de notifications accepte les boutons, sinon une petite fenêtre Snaplume) : quand rien d'autre ne montre la capture, toujours ou jamais.
- **Son de capture** optionnel, et un **menu de notification plus court** avec les sous-menus « Plus de captures », « Vidéo » et « Dernière capture », et « Ouvrir l'image du presse-papiers ».
- **Win+Maj+S pour Snaplume** (option) : le raccourci de Windows ouvre la capture de zone de Snaplume au lieu de l'Outil Capture.
- Multi-écrans et hauts DPI (Per-Monitor v2) : des captures exactes au pixel sur chaque écran.

### Éditeur

- **Formes** : flèches (simple, double ou sans pointe), lignes, rectangles, ellipses, crayon à main levée. <kbd>Maj</kbd> pour les angles à 45°, les carrés et les cercles.
- **Texte** dans n'importe quelle police installée, en gras ou en italique, aligné au début, au centre ou à la fin (texte de droite à gauche compris), avec halo de lisibilité, contour de la couleur de votre choix ou fond plein.
- **Flèches et lignes courbes** : une poignée au milieu les courbe ; un double-clic ou « Redresser » les remet droites.
- **Bulles de dialogue** : une option du texte, avec une pointe déplaçable.
- **Numéros d'étapes** : chaque clic ajoute le numéro ou la lettre suivante, en cinq styles (rond, rond avec repère, bulle, épingle, rond sombre) ; supprimer une étape renumérote les suivantes.
- **54 tampons vectoriels** : symboles (validé, refusé, attention, bug…), tampons de texte (APPROUVÉ, CONFIDENTIEL, BROUILLON…) et curseurs de souris, plus **Mes tampons**, vos propres images PNG, JPEG ou WebP (gardées dans le document, qui s'ouvre donc partout).
- **Surligneur, projecteur, loupe** pour guider le regard, et **pixelisation, flou ou boîte pleine** pour masquer ce qui doit rester privé ; la zone masquée est brûlée dans l'image enregistrée.
- **Masquer les données sensibles** : un clic lit l'image et masque adresses e-mail, numéros de carte, IBAN et numéros de téléphone (un seul <kbd>Ctrl</kbd>+<kbd>Z</kbd> les retire tous). Dates, montants et numéros de commande sont ignorés ; c'est une suggestion, vérifiez le résultat.
- **Opacité** des formes, flèches, lignes, dessins, textes, surlignages et étapes, de 10 à 100 %, et une boîte de couleurs avec les **10 dernières couleurs** et une **pipette** pour prendre une couleur dans l'image.
- **Insertion d'images, comme dans Paint** : collez (<kbd>Ctrl</kbd>+<kbd>V</kbd>), ouvrez un fichier, glissez-déposez ou faites une nouvelle capture d'une zone, puis déplacez et redimensionnez l'image avant de la fixer. Posée à côté de la capture, elle l'agrandit pour contenir les deux.
- **Recadrage** avec ratio (libre, d'origine, 16:9, 4:3, 1:1, 9:16 et les vôtres), **rognage des bords** (marges unies retirées d'un coup), **redimensionnement** (pixels ou pourcentage), **rotation et miroir** (toute la capture, annotations comprises), **bordures** en un clic (contour noir, cadre blanc, ombre, coins arrondis, bords déchirés, avec un aperçu de votre capture) et **effets** plus fins. Coins arrondis, bords déchirés et ombres restent **transparents** en PNG et WebP.
- **Fond de présentation** (marge, couleur unie ou dégradé, ratio) et **réglages de l'image** (luminosité, contraste, noir et blanc, inversion) sur toute l'image ou une zone.
- **Filigrane** (Paramètres › Général) : texte ou image, position, taille et opacité, ajouté aux images enregistrées, copiées, exportées, imprimées et glissées.
- **Styles prédéfinis par outil** : un clic sur un outil propose ses styles ; ajoutez les vôtres. **Copiez le style** d'une annotation et collez-le sur d'autres (<kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>C</kbd> / <kbd>V</kbd>).
- **Sélection multiple** : tracez un cadre, <kbd>Maj</kbd>+clic ou <kbd>Ctrl</kbd>+<kbd>A</kbd>, puis déplacez, supprimez, coupez, copiez, restylez ou réordonnez-les ensemble. Des **repères d'alignement** aimantent bords et centres aux autres annotations et à l'image (maintenez <kbd>Alt</kbd> pour les couper), et le clic droit permet de les **aligner** et de les **répartir**.
- Annuler / rétablir (jusqu'à 100 étapes), et des annotations **toujours modifiables** après enregistrement : dupliquez-les, copiez-collez-les, mettez-les au premier plan ou à l'arrière-plan (clic droit ou clavier).
- Export en **PNG, JPEG, WebP, BMP ou GIF**, **impression**, **envoi par e-mail** avec votre messagerie locale, **épinglage** de l'image à l'écran, **glisser** vers une autre application depuis sa poignée, ou **copie comme fichier**.
- **Copier comme** chemin, lien Markdown, balise HTML ou URI de données, et **Ouvrir avec** les éditeurs d'images de votre choix (Paramètres › Général) ; Snaplume propose de recharger l'image quand ils l'enregistrent.
- Les photos de téléphones et d'appareils photo s'affichent **à l'endroit** (orientation EXIF), ici comme partout dans Snaplume.

### Vidéo

- **Enregistrement** d'une zone (ou de l'emplacement d'une fenêtre) ou d'un écran entier. Avant de démarrer, une barre permet de choisir le **micro**, le **son de l'ordinateur**, la **webcam** (caméra, coin, taille), le **zoom sur les clics** (la vidéo s'approche un instant de l'endroit cliqué) et la **taille de la zone** (1280 × 720, 1920 × 1080…) avec un cadre déplaçable ; puis compte à rebours de 3 secondes, pause et reprise, et un **vu-mètre du micro** pendant l'enregistrement.
- **Clics mis en évidence**, **webcam en incrustation**, et **pointeur de la souris** affiché ou masqué (Paramètres › Vidéo) ; les barres flottantes et le cadre rouge restent hors de la vidéo.
- **Touches à l'écran** : les raccourcis tapés (ou toutes les touches) s'affichent en pastilles en bas de la vidéo. Raccourcis seuls par défaut, pour qu'un mot de passe tapé n'apparaisse jamais. Windows et X11.
- **Format et compression des enregistrements** (Paramètres › Vidéo) : MP4 H.264, ou H.265 enregistré directement si le PC a un encodeur ; AV1 et WebM sont convertis juste après l'enregistrement ; une qualité ou une **taille maximale** (Discord 10 Mo, e-mail 20 Mo, votre taille).
- **Lecteur intégré** façon mpv : fenêtre noire épurée, messages à l'écran, tout au clavier.
- **Découpe** (points d'entrée / de sortie) et export de l'extrait en MP4, **passages coupés** (<kbd>X</kbd>), conversion d'une vidéo ou d'un extrait en **GIF** animé (images par seconde, taille, vitesse, boucle), ou enregistrement de l'**image affichée** comme capture.
- **Exporter / compresser** (<kbd>C</kbd> dans le lecteur) : MP4 H.264, H.265, AV1, WebM ou WebP animé, sous une taille maximale, sans les passages coupés, **sans le son** ou à une autre **vitesse** (de 0,5× à 2×) : Snaplume baisse la définition et la fluidité plutôt que de flouter l'image, et prévient à l'avance quand une vidéo est trop longue pour cette taille.
- **Module ffmpeg optionnel** pour les formats web : téléchargé à la demande depuis Paramètres › Vidéo (environ 81 Mo, version LGPL), vérifié avec une empreinte SHA-256 inscrite dans Snaplume avant installation ; un ffmpeg déjà présent dans le PATH est utilisé tel quel. Sous Linux, c'est le ffmpeg du système.

### Organiser et partager

- **Panneau « Mes captures »** collé à la barre des tâches dans le coin de l'écran, avec les **espaces de travail dans un panneau latéral**, et une grande **fenêtre d'espace de travail**.
- **Espaces de travail** = des dossiers : sous-dossiers du dossier des captures par défaut, ou **n'importe quel dossier de votre choix** (autre disque, dossier de projet, partage réseau). Créer, renommer, changer de dossier, retirer, et déplacer les captures par glisser-déposer ; retirer un espace qui a son propre dossier n'efface jamais vos fichiers.
- Glissez les captures dans un mail, une messagerie ou un document ; déposez des images pour les importer.
- **Générateur de documents** : transformez une sélection de captures en document **PDF, Word (DOCX), HTML ou Markdown**, dans l'ordre de votre choix.
- **Combiner** 2 à 30 captures côte à côte ou empilées, et **Convertir** une sélection vers un autre format ou une taille plus petite (nouveaux fichiers, jamais d'écrasement).
- **Impression** d'une sélection (une capture par page, chaque page dans l'orientation de son image) ou **envoi par e-mail** avec votre messagerie.
- **Recherche, filtre et tri** dans la galerie : cherchez par nom, par **étiquettes et notes**, et dans le **texte des images** (si l'OCR est disponible) ; affichez toutes les captures, les images, les vidéos, les **favoris** (<kbd>F</kbd> ajoute une étoile) ou une étiquette ; triez par date, nom ou taille, et choisissez des vignettes petites, moyennes ou grandes.
- **Étiquettes et note** sur chaque capture (<kbd>T</kbd>), signalées sur la vignette.
- **Nettoyage** (option, Paramètres › Général) : les captures de plus de 7, 30, 90 ou 365 jours partent à la corbeille, seulement celles faites par Snaplume et jamais les favoris.
- **Noms de fichiers selon un modèle** (Paramètres › Général) : `{date}`, `{time}`, `{year}`, `{month}`, `{day}`, `{counter}`, `{workspace}`, `{window}`, `{app}`, `{width}`, `{height}` ; PNG, JPEG ou WebP, dossier configurable (par défaut : `Images\Snaplume`).
- **Mises à jour** : Snaplume peut vérifier s'il existe une nouvelle version, puis la télécharger et l'installer (installeur, MSI, copie portable, .deb ou .rpm), le fichier étant vérifié avant usage.

### Langues et thèmes

- **6 langues** : anglais, français, allemand, espagnol, italien et arabe (interface de droite à gauche).
- Thème **clair, sombre ou automatique**, qui suit le système même pendant l'utilisation, et les couleurs du **contraste élevé** de Windows ou du bureau.
- **Accessible** : chaque contrôle a un nom pour les lecteurs d'écran ; dans l'éditeur, <kbd>F6</kbd> passe de la barre d'outils à l'image et <kbd>Tab</kbd> sélectionne l'annotation suivante.
- **Mode portable**, **installeur** (lancement au démarrage de Windows coché par défaut), **paquets Linux**, icône de notification (capture de la fenêtre active, pause d'un enregistrement, retardateur), raccourcis globaux configurables, navigation au clavier et **ligne de commande** scriptable.
- **Sauvegarde des paramètres** : exportez-les, importez-les ou réinitialisez-les dans Paramètres › Général (un fichier importé est vérifié et ne s'applique qu'à l'enregistrement ; la réinitialisation garde le dossier des captures et les espaces de travail).

## Aperçus

> Les images ci-dessous sont des maquettes vectorielles dessinées d'après l'interface réelle (couleurs, disposition, libellés), nettes à toutes les tailles. L'interface est montrée en anglais ; elle s'affiche en français sur un Windows en français.

<table>
  <tr>
    <td width="50%"><img src="docs/assets/quick-panel.svg" alt="Le panneau sombre « Mes captures » avec le menu de capture ouvert, le bouton d'enregistrement vidéo, les actions Éditer, Texte et Copier et une galerie de miniatures" /></td>
    <td width="50%"><img src="docs/assets/editor.svg" alt="L'éditeur en thème clair avec une capture annotée : flèche, étapes numérotées, surligneur, e-mail pixelisé, loupe et tampon APPROVED" /></td>
  </tr>
  <tr>
    <td align="center"><b>Panneau rapide</b> : capturer, enregistrer, éditer, lire le texte, copier.</td>
    <td align="center"><b>Éditeur</b> : flèches, étapes, tampons, pixelisation, loupe…</td>
  </tr>
  <tr>
    <td><img src="docs/assets/workspace.svg" alt="La fenêtre d'espace de travail avec la liste des espaces (Base, Project Atlas, Bug reports, Documentation…) et deux captures glissées vers un espace" /></td>
    <td><img src="docs/assets/player.svg" alt="Le lecteur vidéo intégré avec une sélection de découpe sur la barre de temps et les boutons d'export Trim, GIF et Frame" /></td>
  </tr>
  <tr>
    <td align="center"><b>Espaces de travail</b> : un sous-dossier par projet, glisser-déposer.</td>
    <td align="center"><b>Lecteur</b> : découpe, export GIF et image.</td>
  </tr>
  <tr>
    <td colspan="2"><img src="docs/assets/themes.svg" alt="La fenêtre des paramètres coupée en diagonale entre le thème clair et le thème sombre" /></td>
  </tr>
  <tr>
    <td colspan="2" align="center"><b>Thèmes clair et sombre</b>, ou automatique comme Windows.</td>
  </tr>
</table>

## Télécharger

Le plus simple : ouvrez la [**page de téléchargement**](https://mrddream.github.io/Snaplume/fr/#download). Elle choisit le bon fichier pour votre système et vous guide pour l'installation en trois étapes.

Tous les fichiers sont aussi sur la [page des versions](https://github.com/MrDDream/Snaplume/releases/latest) :

| Paquet | Fichier | Pour qui |
|---|---|---|
| **Installeur** | `Snaplume-Setup-<version>.exe` | La plupart des utilisateurs : installation classique avec raccourci dans le menu Démarrer et désinstalleur. |
| **Portable** | `Snaplume-<version>-portable.zip` | Clés USB et PC verrouillés : décompressez n'importe où et lancez `Snaplume.exe` ; les paramètres restent dans le dossier. |
| **MSI** | `Snaplume-<version>-x64.msi` | Services informatiques : installation pour tous les utilisateurs dans `Program Files`, via Intune, une stratégie de groupe ou `msiexec /i Snaplume-<version>-x64.msi /qn` (`DESKTOPSHORTCUT=1` ajoute un raccourci sur le bureau). |
| **Linux (Debian, Ubuntu…)** | `snaplume_<version>-1_amd64.deb` (ou `arm64`) | `sudo apt install ./snaplume_<version>-1_amd64.deb` : les dépendances (GStreamer, ffmpeg, Tesseract…) sont installées avec. |
| **Linux (Fedora…)** | `snaplume-<version>-1.x86_64.rpm` (ou `aarch64`) | `sudo dnf install ./snaplume-<version>-1.x86_64.rpm`. |

Tous sont autonomes : **aucune installation de .NET n'est nécessaire**. Chaque version publie aussi `SHA256SUMS.txt` (Windows) et `SHA256SUMS-linux.txt` pour vérifier les téléchargements.

**Configuration requise** : Windows 10 version 2004 (mise à jour de mai 2020) ou plus récent, ou Windows 11, 64 bits (x64) ; ou une distribution Linux récente (session X11 ou Wayland), x64 ou arm64.

> [!NOTE]
> **Linux sous Wayland** (par défaut sous Ubuntu et Fedora) : les captures, la capture défilante et les vidéos passent par les portails du système, qui demandent votre autorisation la première fois. Les fenêtres ne sont pas détectées sous la souris (sélection par glisser), les clics ne peuvent pas être mis en évidence dans les vidéos, et les raccourcis globaux demandent KDE ou GNOME 48+ (ailleurs, liez un raccourci du système à `snaplume --capture region`). Sous GNOME, l'icône de notification demande l'extension AppIndicator. Une session X11 a toutes les fonctions.

> [!NOTE]
> Les exécutables ne sont pas encore signés : au premier lancement, Windows SmartScreen peut afficher *« Windows a protégé votre ordinateur »*. Cliquez sur **Informations complémentaires › Exécuter quand même**. Vous pouvez vérifier le fichier avec `SHA256SUMS.txt`, ou [le compiler vous-même](#compiler-depuis-les-sources).

**Mode portable** : un fichier vide nommé `portable` à côté de `Snaplume.exe` (déjà présent dans le zip) garde les paramètres dans ce dossier au lieu de `%APPDATA%\Snaplume`.

## Raccourcis par défaut

### Globaux (modifiables dans Paramètres › Raccourcis clavier)

| Action | Raccourci |
|---|---|
| Zone, fenêtre ou élément | <kbd>Impr. écran</kbd> |
| Écran entier (sous la souris) | <kbd>Maj</kbd> + <kbd>Impr. écran</kbd> |
| Fenêtre active | <kbd>Alt</kbd> + <kbd>Impr. écran</kbd> |
| Répéter la dernière zone | <kbd>Ctrl</kbd> + <kbd>Impr. écran</kbd> |
| Zone avec retardateur | <kbd>Ctrl</kbd> + <kbd>Maj</kbd> + <kbd>Impr. écran</kbd> |
| Démarrer / arrêter une vidéo | <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>Impr. écran</kbd> |
| Capturer du texte (OCR) | aucun par défaut, à définir dans les paramètres |
| QR code, capture défilante, pipette, capture épinglée, captures à intervalle, modifier ou copier la dernière capture, ouvrir l'image du presse-papiers, pause / reprise de l'enregistrement, panneau Mes captures | aucun par défaut, à définir dans les paramètres (Paramètres › Raccourcis clavier les range en cartes, avec un bouton Effacer et **Rétablir les raccourcis par défaut**) |

> [!TIP]
> Un raccourci ne peut appartenir qu'à une seule application. Si un autre outil (Outil Capture de Windows, OneDrive, Dropbox…) utilise déjà <kbd>Impr. écran</kbd>, Snaplume vous prévient. Sous Windows 11, où l'Outil Capture prend cette touche, cliquez sur **Utiliser Impr. écran pour Snaplume** dans Paramètres › Raccourcis clavier. Pour utiliser <kbd>Win</kbd>+<kbd>Maj</kbd>+<kbd>S</kbd> avec Snaplume, activez l'option dans Paramètres › Raccourcis clavier.

### Pendant la sélection d'une zone

<kbd>Glisser</kbd> zone libre · <kbd>Clic</kbd> ou <kbd>Entrée</kbd> fenêtre ou élément survolé · <kbd>Molette</kbd> élément parent / enfant · <kbd>F</kbd> écran entier · <kbd>A</kbd> tous les écrans · <kbd>R</kbd> ratio (libre, 16:9, 4:3, 1:1, les vôtres) · <kbd>S</kbd> taille fixe (tapez `800x600`, puis <kbd>Entrée</kbd>) · <kbd>Flèches</kbd> déplacer le viseur de 1 px (<kbd>Maj</kbd> 10 px) · <kbd>Échap</kbd> ou clic droit annuler

### Éditeur

| Outil | Touche | Outil | Touche | Outil | Touche |
|---|---|---|---|---|---|
| Sélection | <kbd>V</kbd> | Texte | <kbd>T</kbd> | Projecteur | <kbd>O</kbd> |
| Flèche | <kbd>A</kbd> | Numéros d'étapes | <kbd>N</kbd> | Pixeliser | <kbd>B</kbd> |
| Ligne | <kbd>L</kbd> | Tampons | <kbd>S</kbd> | Loupe | <kbd>M</kbd> |
| Rectangle | <kbd>R</kbd> | Crayon | <kbd>P</kbd> | Recadrer | <kbd>C</kbd> |
| Ellipse | <kbd>E</kbd> | Surligneur | <kbd>H</kbd> | | |

<kbd>Ctrl</kbd>+<kbd>S</kbd> enregistrer · <kbd>Ctrl</kbd>+<kbd>Maj</kbd>+<kbd>S</kbd> exporter · <kbd>Ctrl</kbd>+<kbd>C</kbd> copier (les annotations sélectionnées, ou l'image) · <kbd>Ctrl</kbd>+<kbd>Maj</kbd>+<kbd>C</kbd> copier comme fichier · <kbd>Ctrl</kbd>+<kbd>X</kbd> couper · <kbd>Ctrl</kbd>+<kbd>V</kbd> coller · <kbd>Ctrl</kbd>+<kbd>D</kbd> dupliquer · <kbd>Ctrl</kbd>+<kbd>A</kbd> tout sélectionner · <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>C</kbd> / <kbd>V</kbd> copier / coller le style · <kbd>Ctrl</kbd>+<kbd>Maj</kbd>+<kbd>X</kbd> rogner les bords · <kbd>Ctrl</kbd>+<kbd>Maj</kbd>+<kbd>↑</kbd> / <kbd>↓</kbd> premier plan / arrière-plan · <kbd>Ctrl</kbd>+<kbd>P</kbd> imprimer · <kbd>Ctrl</kbd>+<kbd>R</kbd> redimensionner · <kbd>Ctrl</kbd>+<kbd>Z</kbd> / <kbd>Ctrl</kbd>+<kbd>Y</kbd> (ou <kbd>Ctrl</kbd>+<kbd>Maj</kbd>+<kbd>Z</kbd>) annuler / rétablir · <kbd>Ctrl</kbd>+<kbd>Molette</kbd>, <kbd>Ctrl</kbd>+<kbd>+</kbd> / <kbd>Ctrl</kbd>+<kbd>-</kbd> zoom · <kbd>Ctrl</kbd>+<kbd>0</kbd> 100 % · <kbd>Flèches</kbd> déplacer la sélection de 1 px (<kbd>Maj</kbd> 10 px) · <kbd>Suppr</kbd> supprimer · <kbd>Échap</kbd> annuler le texte en cours (<kbd>Ctrl</kbd>+<kbd>Entrée</kbd> le valide) · <kbd>F6</kbd> barre d'outils / image · <kbd>Tab</kbd> annotation suivante

### Lecteur vidéo

<kbd>Espace</kbd> ou <kbd>P</kbd> lecture / pause · <kbd>←</kbd> <kbd>→</kbd> ±5 s (<kbd>Maj</kbd> ±1 s) · <kbd>↑</kbd> <kbd>↓</kbd> ±1 min · <kbd>Début</kbd> retour au début · <kbd>,</kbd> <kbd>.</kbd> image précédente / suivante · <kbd>[</kbd> <kbd>]</kbd> vitesse (<kbd>Maj</kbd> diviser / multiplier par 2) · <kbd>Retour arrière</kbd> vitesse normale · <kbd>9</kbd> <kbd>0</kbd> volume · <kbd>M</kbd> muet · <kbd>L</kbd> boucle · <kbd>F</kbd> ou <kbd>Entrée</kbd> plein écran · <kbd>Échap</kbd> quitter le plein écran, annuler un export ou fermer

<kbd>I</kbd> / <kbd>O</kbd> début / fin de l'extrait (<kbd>Maj</kbd>+<kbd>I</kbd> / <kbd>Maj</kbd>+<kbd>O</kbd> effacer) · <kbd>X</kbd> couper le passage entre les deux (<kbd>Maj</kbd>+<kbd>X</kbd> rétablir) · <kbd>E</kbd> exporter l'extrait (MP4) · <kbd>C</kbd> exporter / compresser (H.264, H.265, AV1, WebM, WebP, taille maximale) · <kbd>G</kbd> créer un GIF · <kbd>S</kbd> enregistrer l'image · <kbd>Ctrl</kbd>+<kbd>O</kbd> ouvrir dans le lecteur par défaut · <kbd>F1</kbd> aide · <kbd>Q</kbd> fermer

Souris : clic lecture / pause · double-clic plein écran · <kbd>Molette</kbd> ±10 s · <kbd>Ctrl</kbd>+<kbd>Molette</kbd> volume

### Capture épinglée

<kbd>Glisser</kbd> déplacer · <kbd>Molette</kbd> ou <kbd>+</kbd> / <kbd>-</kbd> zoom (de 10 à 400 %) · <kbd>Ctrl</kbd>+<kbd>Molette</kbd> opacité · <kbd>0</kbd> 100 % · double-clic modifier · <kbd>Ctrl</kbd>+<kbd>C</kbd> copier · <kbd>Échap</kbd> fermer · clic droit pour le reste

### Galerie

<kbd>F</kbd> ajouter aux / retirer des favoris · <kbd>T</kbd> étiquettes et note · <kbd>Suppr</kbd> mettre à la corbeille

## Ligne de commande

```text
Snaplume.exe [--tray] [--capture region|screen|all|window|repeat|text|scrolling|qr|color|pin] [--delay N]
             [--region X,Y,L,H] [--output fichier|dossier] [--format png|jpeg|webp] [--clipboard]
             [--interval N] [--count N] [--workspace nom] [--record region|screen] [--duration N] [--exit]
             [--settings] [--window] [fichier]
Snaplume.exe --help | --version
```

| Option | Effet |
|---|---|
| `--tray` | Démarre discrètement dans la zone de notification. |
| `--capture <mode>` | Capture immédiatement : `region` (zone), `screen` (écran), `all` (tous les écrans), `window` (fenêtre active), `repeat` (dernière zone), `text` (OCR), `scrolling` (défilante), `qr` (QR code), `color` (copie la couleur d'un pixel), `pin` (épingle une zone à l'écran). |
| `--delay N` | Attend N secondes avant la capture. |
| `--region X,Y,L,H` | Capture cette zone (en pixels du bureau) sans la sélectionner. |
| `--output fichier\|dossier` | Enregistre la capture dans ce fichier (remplacé s'il existe) ou dans ce dossier, au lieu de l'espace de travail. |
| `--format png\|jpeg\|webp` | Format de l'image (sinon l'extension de `--output`, sinon les paramètres). |
| `--clipboard` | Copie la capture dans le presse-papiers seulement, sans fichier. |
| `--interval N` / `--count N` | Prend une capture toutes les N secondes / ce nombre de fois. |
| `--workspace nom` | Enregistre dans cet espace de travail (créé si besoin). |
| `--record region\|screen` | Démarre un enregistrement vidéo. |
| `--duration N` | Arrête l'enregistrement après N secondes. |
| `--exit` | Quitte une fois la capture ou l'enregistrement terminé. |
| `--settings` / `--window` | Ouvre les paramètres / la fenêtre d'espace de travail. |
| `fichier` | Ouvre une image dans l'éditeur ou une vidéo dans le lecteur. |
| `--help` / `--version` | Liste les options / affiche la version, puis quitte. |

Si Snaplume est déjà lancé, la commande est transmise à l'instance ouverte (par un canal réservé à l'utilisateur courant). Une option erronée ou une zone hors des écrans affiche une erreur, et le code de sortie vaut 2.

```powershell
Snaplume.exe --capture screen --exit                                # une capture puis quitter
Snaplume.exe --capture region --delay 5 --workspace "Projet client" # zone après 5 s, dans un espace
Snaplume.exe --record screen --duration 30 --exit                   # vidéo de l'écran de 30 s
Snaplume.exe --region 0,0,1280,720 --output captures\accueil.png --exit # une zone fixe dans un fichier
Snaplume.exe --capture window --clipboard --exit                    # fenêtre active, presse-papiers seul
```

## Vie privée

Snaplume fonctionne **100 % hors ligne** :

- pas de compte, pas de connexion, pas d'envoi dans le cloud, pas de télémétrie, pas de statistiques, pas de publicité ;
- le réseau n'est utilisé qu'à votre demande, et uniquement avec GitHub :
  - la **vérification des mises à jour** (Paramètres › À propos, ou sa vérification quotidienne, désactivée par défaut) demande la dernière version et n'envoie rien d'autre ;
  - « Télécharger et installer » récupère le paquet adapté à votre installation (installeur, MSI, zip portable, .deb ou .rpm) depuis les versions du projet, dans un dossier qui n'appartient qu'à vous, et vérifie son empreinte SHA-256 avec la liste publiée, une nouvelle fois juste avant de l'installer ;
  - le **module ffmpeg** optionnel n'est téléchargé que si vous cliquez sur Installer, et vérifié avec une empreinte SHA-256 inscrite dans Snaplume ;
- l'OCR utilise le moteur de reconnaissance de texte intégré à Windows (Tesseract sous Linux), les QR codes sont décodés localement ;
- l'e-mail passe par **votre** logiciel de messagerie, le générateur de documents écrit des fichiers locaux ;
- les captures sont de simples fichiers dans le dossier de votre choix (par défaut `Images\Snaplume`), les paramètres un fichier JSON dans `%APPDATA%\Snaplume` (ou à côté de l'application en mode portable).

## Compiler depuis les sources

Prérequis : le [SDK .NET 10](https://dotnet.microsoft.com/download). L'interface utilise [Avalonia](https://avaloniaui.net/) : le même code tourne sous Windows et Linux.

```powershell
git clone https://github.com/MrDDream/Snaplume.git
cd Snaplume
dotnet build Snaplume.slnx
dotnet test tests/Snaplume.Tests
# Windows
dotnet run --project src/Snaplume.App -f net10.0-windows10.0.19041.0
# Linux
dotnet run --project src/Snaplume.App -f net10.0
```

Paquets de version (zip portable, installeur, MSI et `SHA256SUMS.txt` dans `artifacts/`) :

```powershell
pwsh build/build-release.ps1
# ou, avec Windows PowerShell 5.1 :
powershell -ExecutionPolicy Bypass -File build\build-release.ps1
```

L'installeur nécessite [Inno Setup 6](https://jrsoftware.org/isinfo.php) et le MSI [WiX Toolset 5](https://wixtoolset.org/) (`dotnet tool install --global wix --version 5.0.2`) ; chaque étape est ignorée si son outil n'est pas installé. Le MSI demande aussi les DLL du runtime Visual C++ d'une installation de Visual Studio (déploiement local). L'enregistrement vidéo s'appuie sur le runtime Microsoft Visual C++ 2015-2022 x64, que le script de version inclut. L'icône de l'application est générée par `tools/make-icon.ps1`.

Paquets Linux (`.deb` et `.rpm`, x64 et arm64, dans `artifacts/linux/`), depuis Windows ou Linux avec [nfpm](https://nfpm.goreleaser.com/) :

```powershell
pwsh build/build-linux.ps1
```

Les dépendances sont décrites dans [packaging/linux/README.md](packaging/linux/README.md).

## Structure du projet

```text
Snaplume.slnx
src/Snaplume.Core/              code commun à tous les systèmes (net10.0)
  Editor/       modèle d'annotations, rendu, effets et bordures, loupe, tampons, styles, annuler/rétablir
  Capturing/    capture défilante et recollage, modèle de sélection et géométrie
  Player/       export vidéo : GIF, formats web, taille maximale, module ffmpeg, formats d'enregistrement
  Recording/    zoom sur les clics, encodeur GIF
  Export/       générateur de documents (PDF, Word, HTML)
  Imaging/      images en mémoire, fichiers image, contours de texte (SkiaSharp, HarfBuzz)
  Platform/     interfaces des services fournis par chaque système
  Languages/    traductions de l'interface, un fichier JSON par langue
  Core/         paramètres, espaces de travail, traductions, fichiers, ligne de commande, mises à jour
src/Snaplume.App/               l'interface Avalonia (versions Windows et Linux)
  Editor/ Capturing/ Recording/ Player/ Workspace/ Preferences/ Ocr/ Qr/ Export/ Themes/ Ui/
src/Snaplume.Platform.Windows/  Win32, WinRT (OCR, vidéo), ScreenRecorderLib, MAPI, impression
src/Snaplume.Platform.Linux/    X11, portails Wayland (D-Bus), GStreamer, ffmpeg, Tesseract
tests/Snaplume.Tests/           tests xUnit, rendu Avalonia sans écran
build/          scripts de version (Windows : zip, Inno Setup, MSI ; Linux : .deb/.rpm), sommes de contrôle
packaging/linux/                configuration nfpm, fichier .desktop, métadonnées AppStream, icônes
packaging/winget/               manifestes winget et marche à suivre pour les soumettre
docs/           site web (GitHub Pages), maquettes et identité visuelle
tools/          générateur d'icône
```

## Feuille de route

La version 1.5 apporte tout ce qui est décrit ci-dessus (voir [les nouveautés](https://github.com/MrDDream/Snaplume/releases/tag/v1.5.0)). Pistes pour la suite, contributions bienvenues :

- [x] Version Linux (.deb et .rpm, x64 et ARM64)
- [ ] Paquet winget (manifestes prêts dans `packaging/winget`) et Scoop
- [ ] Exécutables signés (fini l'avertissement SmartScreen)
- [ ] Davantage de langues d'interface
- [ ] Version Windows ARM64

Les services en ligne (envoi, liens de partage, comptes) sont **volontairement exclus**.

## Contribuer

Signalements de bugs, traductions et pull requests sont les bienvenus : voir [CONTRIBUTING.md](CONTRIBUTING.md). Pour ajouter une langue, copiez `src/Snaplume.Core/Languages/en.json`, traduisez les valeurs, déclarez la langue dans `src/Snaplume.Core/Core/Loc.cs` et dans `build/build-release.ps1`, puis proposez une pull request (détails dans CONTRIBUTING.md).

## Remerciements

Snaplume s'appuie sur ces projets libres :

| Projet | Utilisé pour | Licence |
|---|---|---|
| [Avalonia](https://avaloniaui.net/) | interface sous Windows et Linux | MIT |
| [SkiaSharp](https://github.com/mono/SkiaSharp) et HarfBuzzSharp | fichiers image, dessin, mise en forme du texte | MIT |
| [ScreenRecorderLib](https://github.com/sskodje/ScreenRecorderLib) | enregistrement d'écran sous Windows (Media Foundation) | MIT |
| [GStreamer](https://gstreamer.freedesktop.org/) | enregistrement et lecture vidéo sous Linux (paquets du système) | LGPL |
| [FFmpeg](https://ffmpeg.org/) | formats web et compression (module optionnel, [version LGPL de BtbN](https://github.com/BtbN/FFmpeg-Builds) sous Windows ; paquet du système sous Linux) | LGPL |
| [Tesseract](https://github.com/tesseract-ocr/tesseract) | reconnaissance de texte sous Linux (paquet du système) | Apache-2.0 |
| [Tmds.DBus.Protocol](https://github.com/tmds/Tmds.DBus) | portails du bureau et notifications sous Linux | MIT |
| [ZXing.Net](https://github.com/micjahn/ZXing.Net) | lecture de QR codes et codes-barres | Apache-2.0 |
| [Open XML SDK](https://github.com/dotnet/Open-XML-SDK) | génération de documents DOCX | MIT |
| [Inno Setup](https://jrsoftware.org/isinfo.php) | installeur Windows | licence Inno Setup |
| [WiX Toolset](https://wixtoolset.org/) | paquet MSI | MS-RL |
| [nfpm](https://nfpm.goreleaser.com/) | paquets .deb et .rpm | MIT |

Les fichiers PDF sont écrits par le module PDF propre à Snaplume, et la reconnaissance de texte utilise le moteur OCR intégré à Windows (`Windows.Media.Ocr`) ou Tesseract sous Linux. Les fonctionnalités s'inspirent de Screenpresso ; Snaplume est un projet indépendant, sans aucune affiliation.

## Licence

[MIT](LICENSE) © contributeurs de Snaplume. Libre d'utilisation, y compris commerciale.
