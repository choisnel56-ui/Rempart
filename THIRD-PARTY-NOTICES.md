# Composants tiers

Rempart est distribué sous licence MIT (voir `LICENSE`). Il s'appuie sur les composants suivants, qui gardent chacun leur propre licence.

## Microsoft.Web.WebView2 (SDK)

- Auteur : Microsoft
- Licence : licence de type BSD à 3 clauses (voir le paquet NuGet)
- Page : https://www.nuget.org/packages/Microsoft.Web.WebView2

Les bibliothèques du SDK WebView2 sont fournies avec Rempart. Le moteur Microsoft Edge WebView2 (« WebView2 Runtime ») n'est pas inclus : il est présent d'origine sur Windows 11, et se télécharge chez Microsoft sinon.

## AdGuard DNS

Rempart envoie ses requêtes DNS-over-HTTPS au service public AdGuard DNS (https://adguard-dns.io/). Ce service n'est pas inclus dans Rempart et reste soumis aux conditions d'AdGuard.
