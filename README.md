# Rempart

Navigateur web pour Windows, axé sur la vie privée et la sécurité. Il s'appuie sur le moteur Chromium de Microsoft Edge (WebView2).

![Rempart](docs/screenshots/rempart.png)

*Les onglets et l'adresse sont masqués sur la capture.*

## Fonctions

- **Mode HTTPS uniquement** : les pages non chiffrées sont refusées, avec une page d'avertissement.
- **Blocage des traqueurs et des publicités** : une liste intégrée sert de base. Une liste complète (environ 150 000 domaines, au format « hosts ») peut être téléchargée depuis le menu.
- **Blocage des publicités YouTube.**
- **DNS chiffré AdGuard** (DNS-over-HTTPS) : un relais local, qui n'écoute que sur 127.0.0.1, résout les adresses via AdGuard DNS. Ce service bloque aussi publicités, traqueurs et hameçonnage dès le DNS. Le trafic HTTPS n'est jamais déchiffré.
- **Signal « Ne pas vendre » (GPC)** envoyé aux sites.
- **Fenêtres surgissantes bloquées**, et SmartScreen actif.
- **Onglets privés.**
- **Effacement des données de navigation**, à la fermeture ou à la demande.
- **Mots de passe** : jamais enregistrés par défaut. Une option permet de les retenir, mais jamais en navigation privée.
- **Traduction en français** des pages en anglais, via Google Traduction. Le texte à traduire est alors envoyé à Google.
- **Enregistrement** d'une page en PDF, en page complète (.mhtml) ou en texte (.txt), et copie du lien ou du texte de la page.
- **Favoris** : étoile dans la barre d'adresse (Ctrl+D), barre de favoris (Ctrl+Maj+B) et menu Favoris.
- **Page Nouvel onglet personnalisable** : tuiles vers vos sites préférés, à ajouter, modifier, retirer ou déplacer.
- **Page Paramètres** (Ctrl+,) : thème clair, sombre ou « comme Windows », couleur d'accent, zoom par défaut,
  boutons de la barre d'outils, moteur de recherche (DuckDuckGo, Qwant, Startpage, Brave, Ecosia… ou un autre).
- **Zoom** (Ctrl + molette, Ctrl +/−/0), retenu pour chaque site.
- **Onglets** : rouvrir l'onglet fermé (Ctrl+Maj+T), déplacer les onglets en les glissant, menu clic droit.
- **Import des onglets de Chrome et Firefox** : depuis le menu, ou proposé à l'ouverture quand de nouveaux sites y sont ouverts. Lu sur le PC, rien n'est envoyé.
- **Historique** (Ctrl+H) : jamais pour les onglets privés, effacé à la fermeture si l'option est active.
- **Bouclier détaillé** : liste de ce qui a été bloqué sur la page, et blocage désactivable site par site.
- Outils de développement.

Le détail de chaque version est dans [CHANGELOG.md](CHANGELOG.md).

## Prérequis

- Windows 10 ou 11, 64 bits.
- Le runtime **Microsoft Edge WebView2**, déjà présent sur Windows 11.

## Installation

1. Téléchargez `Rempart-Installation-x.y.z.exe` dans la page **Releases** du dépôt.
2. Vérifiez si vous le souhaitez son empreinte SHA-256, indiquée dans la release :
   ```powershell
   Get-FileHash .\Rempart-Installation-1.4.0.exe -Algorithm SHA256
   ```
3. Lancez l'installateur. Il contient sa propre version de .NET : il n'y a rien d'autre à installer. Il n'est pas signé numériquement, donc Windows SmartScreen peut afficher un avertissement.

Au lancement, l'installateur demande s'il faut installer Rempart pour vous seul ou pour tous les utilisateurs :

![Choix du mode d'installation](docs/screenshots/installation/mode.png)

## Mises à jour

Le bouton de mise à jour, à gauche du bouclier, reste gris quand tout est à jour. Il devient
**orange** (« Mise à jour ») quand il y a quelque chose à installer :
- une nouvelle version de Rempart publiée dans la page **Releases** ;
- un nouveau moteur web (WebView2), que Windows a déjà installé : un redémarrage suffit ;
- la liste de blocage, quand elle a plus d'une semaine.

Un clic installe le tout. Pour une nouvelle version de Rempart, l'installateur est téléchargé et
son empreinte SHA-256 est comparée à celle publiée par GitHub. Rempart se ferme, s'installe,
puis se rouvre. La vérification se fait une fois par jour au plus et se désactive dans le menu.
Les nouvelles versions de Rempart ne peuvent être détectées que si le dépôt GitHub est public.

## Utilisation

Le menu « … » donne accès aux onglets, aux favoris, à l'historique, au zoom et aux **Paramètres**.
La page Paramètres regroupe tous les réglages :
- apparence et barre d'outils ;
- recherche et pages de démarrage ;
- protection : HTTPS uniquement, blocage, DNS chiffré, GPC, et exceptions par site ;
- données : effacement, historique, mots de passe ;
- traduction et mises à jour.

Les favoris et raccourcis sont enregistrés dans `%LOCALAPPDATA%\Rempart\favoris.json` et ne sont jamais
effacés avec les données de navigation.

## Compiler depuis les sources

Prérequis :
- le [SDK .NET 10](https://dotnet.microsoft.com/download) ;
- [Inno Setup 6](https://jrsoftware.org/isinfo.php), pour l'installateur.

```powershell
# Application seule
dotnet publish -c Release -r win-x64 --self-contained -o publish -p:DebugType=none -p:DebugSymbols=false

# Application + installateur (résultat dans dist\)
.\installer\build-installer.ps1
```

## Technologies

- C# / WPF, .NET 10
- [Microsoft.Web.WebView2](https://www.nuget.org/packages/Microsoft.Web.WebView2)
- DNS-over-HTTPS (RFC 8484) vers [AdGuard DNS](https://adguard-dns.io/)
- Inno Setup pour l'installateur

## Licence

Distribué sous licence [MIT](LICENSE) : vous pouvez utiliser, copier, modifier et redistribuer ce code librement, à condition de conserver la mention de copyright et le texte de la licence. Le logiciel est fourni « tel quel », sans garantie.
