# Historique des versions

## 1.4.4 — 19 décembre 2026 : flèches de défilement des onglets

- **Flèches ‹ et › de part et d'autre de la barre d'onglets**, quand les onglets ne tiennent plus tous même réduits
  à l'icône. Chaque clic fait défiler de 4 onglets ; la flèche du côté où l'on est déjà au bout est grisée.
  La molette de la souris sur la barre d'onglets la fait aussi défiler.
- **Le bouton « + » (nouvel onglet) reste toujours visible** à droite des onglets, au lieu de sortir de la barre avec eux.

## 1.4.3 — 19 décembre 2026 : tous les onglets visibles

- **Les onglets se partagent la largeur de la fenêtre.** Ils faisaient toujours 220 pixels : quand la fenêtre
  rétrécissait ou qu'il y en avait beaucoup, les derniers sortaient de la barre. Désormais, leur largeur est
  recalculée à chaque redimensionnement, ouverture ou fermeture : le titre se raccourcit, puis seule l'icône
  du site reste (titre complet au survol). L'onglet actif garde son bouton de fermeture le plus longtemps possible.
- Au-delà de ce qui tient même réduit à l'icône (une trentaine d'onglets dans une fenêtre étroite), la barre
  défile comme avant, et l'onglet actif reste toujours visible.

## 1.4.2 — 19 décembre 2026 : mots de passe

- **Mots de passe : question au premier lancement.** Après l'installation, Rempart demande une seule fois
  « Voulez-vous que Rempart retienne vos mots de passe ? ». Rien n'est enregistré sans un « Oui » ;
  on peut changer d'avis dans Paramètres → Données. La question n'est pas posée si l'option est déjà activée.
- **Correction : les mots de passe retenus étaient effacés à la fermeture.** Avec « Effacer les données à la
  fermeture » (activé par défaut), l'effacement supprimait aussi les mots de passe enregistrés, malgré l'option
  « Retenir les mots de passe ». Ils sont désormais conservés (défaut présent depuis la 1.3.0).

## 1.4.1 — 19 décembre 2026 : import proposé à l'installation, sans doublons

- **L'import des onglets n'est plus proposé qu'une fois**, au premier lancement après l'installation de Rempart.
  Ensuite, il reste disponible dans le menu « … » et dans Paramètres → Démarrage, où l'on peut aussi choisir
  de le reproposer à chaque ouverture (quand de nouveaux sites sont ouverts dans Chrome ou Firefox).
- **Import des onglets** : les onglets déjà ouverts dans Rempart (dont les pages de démarrage) sont proposés
  décochés, avec la mention « déjà ouvert dans Rempart » ; un même site ouvert dans Chrome et dans Firefox
  n'est coché qu'une fois (« en double dans la liste »). On peut toujours les cocher à la main.
- Pour reconnaître un onglet déjà ouvert, Rempart ignore le « www. », le « / » final, la partie après « # »
  et les paramètres de langue ou de suivi (`hl`, `utm_…`, `fbclid`…) ; une vidéo YouTube reste distincte d'une autre.

## 1.4.0 — 19 décembre 2026 : reprendre ses onglets

### Importer les onglets de Chrome ou Firefox
- **Menu « … » → Importer les onglets de Chrome ou Firefox…** (aussi dans Paramètres → Démarrage) :
  liste les onglets ouverts dans Google Chrome et Mozilla Firefox (ou ouverts à leur dernière fermeture),
  groupés par navigateur, tous cochés ; on décoche ceux qu'on ne veut pas, puis « Ouvrir ».
- **À l'ouverture de Rempart**, la même fenêtre est proposée quand de nouveaux sites sont ouverts dans
  Chrome ou Firefox depuis la dernière proposition. Désactivable dans la fenêtre elle-même ou dans
  Paramètres → Démarrage.
- Les fichiers de session des deux navigateurs sont lus **en lecture seule, sur ce PC**, même pendant qu'ils
  sont ouverts ; rien n'est envoyé sur Internet et rien n'est modifié chez eux. Rempart ne garde des sites
  proposés qu'une empreinte (hachée), jamais les adresses.
- Seules les adresses sont reprises : les connexions aux sites (cookies) ne suivent pas.
- Un nouvel onglet vide laissé seul est remplacé par les onglets importés.

## 1.3.0 — 17 décembre 2026 : plus convivial, plus modifiable

### Paramètres et apparence
- **Page Paramètres** (menu « … » ou Ctrl+,) : tous les réglages, rangés en sections (Apparence,
  Barre d'outils, Recherche, Démarrage, Favoris, Protection, Exceptions par site, Données et historique,
  Traduction et mises à jour, À propos). Le menu « … » est raccourci d'autant.
- **Thèmes** : sombre, clair ou « comme Windows » (suit le réglage de Windows en direct).
  La barre de titre suit le thème, et les sites qui proposent un mode sombre ou clair s'y accordent.
- **Couleur d'accent** : 7 couleurs proposées, ou n'importe quelle autre.
- **Zoom par défaut** des pages.
- **Barre d'outils réglable** : boutons Accueil et Enregistrer, barre de favoris, tuiles de la page
  Nouvel onglet — chacun peut être masqué.
- **Moteur de recherche au choix** : DuckDuckGo, Qwant, Startpage, Brave Search, Ecosia, Mojeek, Google,
  Bing, ou une adresse personnalisée (avec `%s` à la place des mots cherchés). Il sert aussi dans la page
  Nouvel onglet, qui accepte désormais les adresses comme la barre d'adresse.

### Favoris et page Nouvel onglet
- **Favoris** : étoile dans la barre d'adresse (Ctrl+D), **barre de favoris** (Ctrl+Maj+B) et menu Favoris.
  Clic du milieu ou Ctrl+clic : nouvel onglet. Renommer, ranger et retirer dans les Paramètres.
- **Tuiles de raccourcis** sur la page Nouvel onglet : ajouter, modifier, retirer, déplacer par
  glisser-déposer. Une page peut aussi être ajoutée depuis le menu « … ».
- Les favoris et raccourcis prennent l'icône du site dès qu'il est visité. Ils sont enregistrés dans
  `favoris.json` et ne sont **jamais effacés** avec les données de navigation.

### Navigation
- **Zoom** : Ctrl + molette, Ctrl +/−, Ctrl+0 (aussi au clavier AZERTY), ou menu Zoom. Le zoom est
  **retenu pour chaque site** et indiqué dans la barre d'adresse (un clic le remet à 100 %).
- **Rouvrir l'onglet fermé** (Ctrl+Maj+T), à sa place d'origine. Les onglets privés ne sont jamais retenus.
- **Onglets déplaçables** à la souris, et **menu clic droit** sur un onglet : Nouvel onglet, Actualiser,
  Dupliquer, Fermer, Fermer les autres onglets, Fermer les onglets à droite, Rouvrir l'onglet fermé.
- **Historique** (Ctrl+H) : recherche, regroupement par jour, retrait d'une page ou de tout l'historique.
  Jamais pour les onglets privés ; effacé à la fermeture si « Effacer les données à la fermeture » est actif ;
  désactivable.
- Plein écran depuis le menu ; Alt+Origine pour l'accueil.

### Protection
- **Bouclier détaillé** : un clic montre l'état de la protection sur la page et la **liste des domaines
  bloqués**, avec leur nombre.
- **Exceptions par site** : « Désactiver le blocage sur ce site » depuis le bouclier, quand une page
  s'affiche mal ; case « Toujours autoriser ce site » sur la page d'avertissement HTTPS. Toutes les
  exceptions se consultent et se retirent dans les Paramètres, avec le zoom retenu par site et les
  certificats épinglés.
- « Effacer les données maintenant » efface aussi l'historique, le zoom par site et les onglets fermés
  retenus (favoris, raccourcis et paramètres sont conservés).

### Sous le capot
- Les pages internes (Nouvel onglet, Paramètres, Historique, avertissements) sont servies par
  l'application elle-même. Elles dialoguent avec elle par des adresses `https://rempart.internal/api/…`
  qui ne répondent **qu'aux pages internes** : un site web ne peut ni les appeler ni les utiliser.
- Les pages internes suivent le thème choisi, sans scripts en ligne (politique de sécurité du contenu stricte).
- Variable d'environnement `REMPART_DATA_DIR` pour utiliser un autre dossier de données (tests).

## 1.2.0 — 10 décembre 2026 : bouton de mise à jour
- Bouton dans la barre d'outils : gris quand tout est à jour, **orange** quand une mise à jour existe.
  - Nouvelle version de Rempart sur GitHub : téléchargée, empreinte SHA-256 vérifiée, installée puis Rempart rouvert.
  - Nouveau moteur WebView2 installé par Windows : redémarrage proposé.
  - Liste de blocage de plus d'une semaine : rafraîchie.
- Vérification une fois par jour au plus, désactivable.
- Compilation et test d'installation automatiques par GitHub Actions ; une étiquette `v*` publie
  l'installateur dans les Releases.

## 1.1.2 — 9 décembre 2026
- Licences (MIT et composants tiers) installées avec l'application.
- Compilation sans symboles de débogage.

## 1.0.0 à 1.1.1 — 6 décembre 2026 : premières versions
- Navigateur WPF / WebView2 : onglets, onglets privés, pages de démarrage.
- Mode HTTPS uniquement, blocage des traqueurs et publicités (liste intégrée ou complète), publicités
  YouTube, DNS chiffré AdGuard, signal GPC, fenêtres surgissantes bloquées, SmartScreen.
- Effacement des données à la fermeture ou à la demande ; mots de passe jamais enregistrés par défaut.
- Traduction en français des pages anglaises (Google Traduction, sur demande).
- Enregistrement des pages en PDF, .mhtml ou .txt ; copie du lien ou du texte.
- Installateur Inno Setup, pour soi seul ou pour tous les utilisateurs.
