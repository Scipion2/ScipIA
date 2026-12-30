# ScipIA

Assistant IA qui fonctionne sur ton PC, sans envoyer tes demandes sur internet. Il discute, et crée des applications C# et C bloc par bloc, avec ton accord avant chaque écriture.

- **Local** : le modèle tourne sur le PC avec llama.cpp, toujours hors ligne.
- **Adapté au poste** : ScipIA lit la carte graphique et la mémoire, puis propose les modèles qui conviennent.
- **Sous contrôle** : écriture dans un seul dossier, accord par lot, retour en arrière.
- **Depuis le téléphone** : suivi, accords et demandes par une liaison chiffrée (Android et Tailscale).

## Installer

Windows 10 ou 11, 64 bits : télécharge `ScipIA-Installateur.exe` dans la dernière version publiée (Releases). L'application Android est à côté, `ScipIA.apk`.

L'installateur n'est pas signé par un éditeur reconnu : Windows peut afficher un avertissement.

## Compiler

SDK .NET 10, puis `Launcher/Compiler-ScipIA.cmd` sous Windows ou `Launcher/compiler-scipia.sh` sous Linux. L'architecture, les règles de sécurité et la publication d'une version sont expliquées dans [LISEZMOI.md](LISEZMOI.md).

Une version dérivée doit avoir sa propre clé de mise à jour (`Core/Network/Updater.cs`) et son propre dépôt (`App/depot.txt`).

## Licence

ScipIA est publié sous [GPL v3](LICENSE) : une version modifiée qui est distribuée doit rester open source.

Composants tiers : Avalonia et .NET (MIT), ZXing.Net (Apache 2.0), polices Familjen Grotesk et JetBrains Mono (OFL). llama.cpp, les modèles, le compilateur C et Tailscale ne sont pas inclus : ScipIA les télécharge depuis leur source officielle, après accord.
