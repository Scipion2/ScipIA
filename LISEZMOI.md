# ScipIA 0.9.5

Assistant IA local : discussion, changement de modèle, création de projets C# et C par blocs.

## Dossiers

| Dossier | Contenu |
|---|---|
| Launcher | ScipIA.exe et ScipIA-Console.cmd (Windows), scipia.sh (Linux), scripts de compilation et de test |
| App | Interface console ; fenêtre Avalonia dans Windows ou Linux |
| Modeles | Fichiers .gguf et catalogue.json |
| Outils | llama.cpp, compilateur C et SDK .NET, chacun dans son sous-dossier |
| Projets | Seul dossier où l'agent écrit |
| Journaux | projet-NOM.log (étapes datées), Memoires (échanges par projet), moteur-MODELE.log, progression, sauvegardes (20 dernières versions de chaque fichier, et une copie complète avant chaque retouche), paramètres |
| Telephone | ScipIA.apk pour Android et sa clé de signature |
| Installation | Script de l'installateur Windows |
| Sources | Code de ScipIA |
| Tests | ScipIA.Tests sans paquet externe, ScipIA.User.Tests pour la fenêtre Avalonia, ScipIA.Phone.Tests pour l'application du téléphone |

## Architecture

User -> Api -> Core, dans un seul sens. L'interface passe toujours par ScipiaSession pour les fichiers, le moteur et le réseau.

| Core | Rôle |
|---|---|
| Engine | Modèles et llama-server, toujours lancé avec --offline |
| Planning | Découpage du projet en blocs et contrôle du plan |
| Agent | Écriture, compilation, correction, reprise |
| Memory | Mémoire des échanges et dossier de chaque projet |
| Permissions | Lots soumis à l'utilisateur |
| Workspace | Accès contrôlé aux fichiers |
| Compilers | Commandes fixes, jamais choisies par le modèle |
| Network | Accès à internet limité dans le temps |
| Platform | Code propre à un système |

Un fichier contient un seul rôle. Quand une classe est longue, elle est coupée en plusieurs fichiers : ProjectBuilder.cs construit, ProjectBuilder.Corrections.cs corrige, ProjectBuilder.Changes.cs retouche. L'en-tête de chaque fichier dit ce qu'il contient.

## Mémoire des projets

- En mode Discuter, la liste choisit le projet dont on parle. Un projet nommé dans la phrase est reconnu et sélectionné.
- Le modèle reçoit le dossier du projet, relu sur le disque à chaque question : demande d'origine, plan, blocs faits, retouches, code (signatures de tous les fichiers, texte complet des plus utiles), 15 000 caractères au plus.
- Il reçoit aussi la mémoire : les derniers échanges mot pour mot et le résumé des plus anciens. Au-delà de 9 000 caractères, le modèle condense les anciens échanges. Un résumé vide, coupé ou trop long est refusé et rien n'est perdu.
- Une retouche connaît cette mémoire, et s'y ajoute.
- Fichiers : Journaux/Memoires/NOM.json (mémoire) et NOM.txt (texte intégral, jamais condensé). Le bouton Mémoire du projet les montre et peut les effacer.

## Installer ScipIA sur un autre PC

- Lancer ScipIA-Installateur.exe (Windows 10 ou 11, 64 bits). Aucun droit administrateur n'est demandé.
- .NET est fourni pour faire fonctionner ScipIA. Pour créer des projets, il faut aussi le moteur, un modèle et le SDK .NET : Paramètres propose de les télécharger, après accord.
- Sans téléchargement : copier les dossiers Modeles et Outils d'un PC déjà prêt à côté de l'installateur, puis cocher « Modèles et outils posés à côté ». Un modèle dépasse 4 Go : la clé USB doit être en exFAT ou NTFS.
- Mise à jour : relancer l'installateur sur le même dossier, ScipIA fermée. Projets, modèles, outils et journaux restent en place.
- Désinstallation : depuis les paramètres de Windows. Projets et modèles sont gardés, sauf si leur case est cochée.
- Le moteur copié d'un PC avec carte NVIDIA ne convient pas forcément à un PC sans carte NVIDIA. Dans ce cas, supprimer Outils/llama et l'installer depuis Paramètres.

## Mises à jour

- Au lancement, ScipIA lit version.json dans la dernière version publiée sur GitHub (dépôt noté dans App/depot.txt). Rien n'est envoyé. Le réglage se coupe dans Paramètres.
- version.sig est la signature de ce fichier. La clé publique est dans Core/Network/Updater.cs, la clé privée (Cles/mise-a-jour.pem) reste chez l'auteur et n'est jamais publiée. Sans elle, aucune version n'est acceptée.
- « Installer maintenant » ferme ScipIA, installe et rouvre. « Au prochain lancement » télécharge en arrière-plan et installe à la fermeture.
- L'installateur met l'ancienne version de côté et la remet en cas d'échec. Résultat dans Journaux/mise-a-jour.log.
- Une mise à jour ne touche ni Projets, ni Modeles, ni Outils, ni Sources. Le code à jour est sur GitHub.
- Téléphone : l'application compare sa version à celle du PC (Telephone/ScipIA.apk) et la reçoit par la liaison chiffrée. Android vérifie que la clé de signature est la même.
- Publier : augmenter Version dans Directory.Build.props et ApplicationVersion dans ScipIA.User.Android.csproj (0.9.5 donne 905), construire l'APK et l'installateur, lancer Installation/Preparer-Version.sh, puis publier les quatre fichiers en désignant la version comme la dernière (Latest) : ScipIA ne cherche que celle-là.

## Modèles proposés selon le PC

- ScipIA lit la carte graphique (DXGI) et la mémoire au démarrage, puis propose un à trois modèles : conseillé, plus puissant, plus rapide.
- La liste, ses sources et ses empreintes sont dans Core/Engine/ModelAdvisor.cs. Elle ne change qu'avec une nouvelle version de ScipIA.
- La vitesse est estimée : part du modèle lue pour chaque mot, sur la carte puis en mémoire. « Mesurer la vitesse du modèle » donne la vraie valeur.
- Un modèle déjà installé n'est jamais remplacé ni supprimé.
- Sous Linux, seule la mémoire des cartes AMD est lue.

## Retoucher un projet terminé

- Mode Retoucher, depuis la fenêtre ou le téléphone. ScipIA liste les fichiers à changer, demande un accord, compile et corrige.
- La version précédente est copiée avant : elle revient seule si la retouche ne compile pas, et sur demande avec « Annuler la retouche ».

## Règles de code

- La mise en forme (accolades, lignes vides, opérateurs, usings) est appliquée par ScipIA, pas par le modèle.
- Le reste (var, boucles, noms, commentaires) est relu une fois par bloc. La relecture est gardée seulement si le projet compile encore.

## Applications avec fenêtre

- En C# avec Avalonia, sans XAML. Les bibliothèques sont celles de ScipIA (dossier App) : aucun téléchargement.
- Le modèle propose trois styles après le plan. ScipIA vérifie les couleurs et leur contraste, l'utilisateur choisit.
- Le dossier Socle de chaque projet est écrit par ScipIA à chaque compilation : AppStart.cs (démarrage), AppStyle.cs (couleurs, tailles, contrôles prêts à l'emploi) et AppActions.cs (presse-papiers, fichiers, messages, confirmation, minuterie, fermeture).
- L'application compilée et ses bibliothèques sont dans bin/Debug/net10.0 du projet.
- Lancer demande un accord à chaque fois. Si une fenêtre s'arrête sur une erreur, ScipIA propose de corriger le fichier en cause.
- Le programme lancé a les droits de l'utilisateur : il n'est pas isolé.

## Liaison avec le téléphone

| Projet | Rôle |
|---|---|
| ScipIA.Link | Messages, chiffrement, appairage, serveur du PC et client du téléphone |
| ScipIA.User.Mobile | Écrans du téléphone, testables sans téléphone |
| ScipIA.User.Android | Verrou, appareil photo, stockage des clés, service et notifications d'Android |

- Le serveur vit dans la fenêtre du PC (MainWindow.Phone.cs). Ni le Core ni le moteur ne connaissent la liaison.
- Il n'écoute que sur l'adresse Tailscale du PC, port 47615, pendant 6 heures renouvelables.
- Appairage : code de 160 bits, utilisable une fois pendant 5 minutes, remplacé aussitôt par une clé propre au téléphone.
- Chaque connexion : échange ECDH P-256 mélangé à cette clé, puis messages AES-256-GCM numérotés, en plus du chiffrement de Tailscale.
- Tailscale : l'installateur de ScipIA et la page Téléphone téléchargent le programme officiel depuis tailscale.com, vérifient son empreinte et le lancent.
- Sur le téléphone, ScipIA télécharge l'application officielle, vérifie son empreinte, puis Android demande l'accord. Version et empreintes : TailscaleSetup.cs et PackageDownload.cs.
- Clés : protégées par le compte Windows sur le PC (Journaux/telephones.dat), par Android Keystore sur le téléphone.

Recompiler l'application : installer la charge de travail android du SDK .NET et le SDK Android, puis
`dotnet build Sources/ScipIA.User.Android -c Release`, avec la clé du dossier Telephone pour pouvoir mettre à jour l'application installée.

## Limites de la version 0.9

- L'isolation AppContainer n'existe pas encore. ScipIA ne lance un programme généré qu'après un accord, et sans l'isoler du PC.
- Le mode en ligne sert à installer le moteur et les modèles. La recherche web et l'ajout de langages restent à faire.
- Sous Linux, la mise en veille n'est pas bloquée.

## Composants tiers

- ZXing.Net pour les QR codes, licence Apache 2.0.
- Avalonia, licence MIT.
- Polices Familjen Grotesk et JetBrains Mono, licence OFL, textes dans Sources/ScipIA.User.Desktop/Assets.
