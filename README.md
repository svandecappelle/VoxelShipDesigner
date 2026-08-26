# ShipDesign

Générateur procédural de vaisseaux spatiaux en voxels, en .NET 7 / WPF, avec export `.glb` pour
Unity.

Rien n'est modélisé à la main : la coque, les ailes, les nacelles sur pylônes, les moteurs, le
cockpit, la tourelle de commandement, les canons et le détail de surface sont tous construits par
le code à partir d'une cinquantaine de paramètres continus. Deux vaisseaux ne diffèrent que par
ces valeurs et par une graine.

![Vue d'ensemble](docs/images/01-overview.png)

## Sommaire

- [Démarrer](#démarrer)
- [Les réglages sont posés sur le vaisseau](#les-réglages-sont-posés-sur-le-vaisseau)
- [Silhouettes](#silhouettes)
- [Forme libre](#forme-libre)
- [Sculpter à la main](#sculpter-à-la-main)
- [Naviguer dans la vue 3D](#naviguer-dans-la-vue-3d)
- [Rendu studio](#rendu-studio)
- [Rendu physique](#rendu-physique)
- [Planche de présentation](#planche-de-présentation)
- [Détail : les canons en bout d'aile](#détail--les-canons-en-bout-daile)
- [Enregistrer et rouvrir un design](#enregistrer-et-rouvrir-un-design)
- [Livrées](#livrées)
- [Exporter vers Unity](#exporter-vers-unity)
- [Utiliser le générateur sans l'interface](#utiliser-le-générateur-sans-linterface)
- [Architecture](#architecture)
- [Pourquoi des voxels](#pourquoi-des-voxels)
- [Étendre le générateur](#étendre-le-générateur)

## Démarrer

```bash
dotnet run --project src/ShipDesign.App
```

Le vaisseau se régénère à chaque changement de paramètre. La génération tourne sur un thread de
travail : la fenêtre reste utilisable pendant qu'un gros vaisseau se construit, et un gabarit dont
l'encombrement dépasserait le budget est refusé avec un message qui nomme la dimension fautive
plutôt que de faire ramer l'application.

## Les réglages sont posés sur le vaisseau

Le rail de gauche ne garde que ce qui n'a pas de pièce à désigner : silhouettes, classe de coque,
graine, livrée. Tout le reste vit sur le vaisseau lui-même, sous forme d'épingles discrètes posées
sur la pièce que les réglages contrôlent. Cliquer une épingle ouvre son panneau, relié par un trait
de rappel.

![Panneau ancré](docs/images/02-anchored-panel.png)

Huit groupes, huit points d'ancrage : **Forme** (proue), **Dimensions** (maître-bau), **Ailes**
(bout d'aile), **Propulsion** (poupe), **Cockpit**, **Tourelle**, **Nacelles** (nacelle) et
**Surface** (pont arrière).

Quelques comportements voulus :

- Les épingles **disparaissent** quand le vaisseau vient d'un fichier plutôt que des paramètres :
  elles montrent où un groupe de réglages s'accroche, et il n'y a plus de réglages à accrocher.
- Le panneau est placé **une seule fois** à l'ouverture puis figé. Ses réglages déplacent la pièce à
  laquelle il est accroché ; un panneau qui suivrait son ancre glisserait sous le curseur en plein
  geste.
- L'épingle **reste** même quand la pièce est désactivée — sans quoi, ailes décochées, il n'y aurait
  plus aucun moyen de les rallumer. Elle se replie alors sur la racine, là où la pièce s'attache.
- Les épingles situées de l'autre côté de la coque sont **atténuées**, et deux épingles qui se
  superposent à l'écran sont écartées de façon déterministe.
- L'orbite automatique est **suspendue** tant qu'un panneau est ouvert, sans toucher à la valeur de
  l'interrupteur. `Échap` referme.

## Silhouettes

Huit préréglages posent d'un clic la vingtaine de paramètres qui font un type reconnaissable, sans
toucher à la graine ni à la livrée, qui appartiennent à l'utilisateur. Le rail les range par
univers, un pli repliable par franchise.

![Silhouettes](docs/images/03-silhouettes.png)

Le groupe Star Trek en compte quatre : le croiseur Starfleet, le **cube borg**, et les deux **oiseaux
de proie**, klingon et romulien.

![Silhouettes Star Trek](docs/images/08-star-trek.png)

Le **Faucon millénaire** a demandé la première chose du générateur qui ne soit pas symétrique. Tout
le reste s'écrit une fois et se recopie en miroir — c'est la bonne valeur par défaut, un vaisseau
avec une seule aile est une faute et non un dessin — mais ça rendait toute une famille de coques
inatteignable, dont le cargo le plus connu du genre. `CockpitStyle.Nacelle latérale` bâtit une
passerelle au bout d'un bras, sur le seul flanc tribord et par convention, pour qu'un design reste
reproductible au lieu de dépendre du côté que le code aurait tiré.

Les **mandibules sont la planforme**, pas une pièce rapportée — mais la planforme devait être un
**disque**, ce qu'une fourche n'est pas. Être un disque décide bien plus que le contour : c'est ce
qui donne à la coque des ponts concentriques et des nervures radiales au lieu de terrasses courant
de la proue à la poupe, et des terrasses en travers d'une coque ronde sont exactement ce qui faisait
lire le premier essai comme un ovale bosselé plutôt que comme une soucoupe à mâchoires.

`Disque fendu` est donc une planforme à part, et pas la combinaison de deux existantes : le même
cercle que la soucoupe, **retenu aux deux bouts** au lieu d'être refermé. En avant de la station de
proue le contour cesse de se rétrécir, ce qui porte les deux mandibules vers l'avant à bords
parallèles au lieu de les effiler en pointe ; en arrière de la station de poupe il cesse aussi, ce
qui équarrit le tableau que le banc de tuyères doit traverser.

Ce qui manquait encore, c'était la **fente**. Elle s'ouvrait comme une fraction du contour, de 0,76
à la proue jusqu'à zéro à son extrémité : une fraction qui se referme pendant que le contour ne le
fait pas dessine un V, et chaque mandibule sortait en cône terminé en pointe. Elle est maintenant
tenue à **largeur absolue constante** sur la plus grande partie de sa longueur puis refermée par un
quart de cercle — deux bras à bords parallèles, à bouts francs, autour d'un chenal à fond rond. Le
jeu vaut environ deux fois la largeur d'un bras, la proportion que donne la référence.

![Faucon : mâchoires et plan](docs/images/14-falcon-jaws.png)

Et le bras du cockpit a maintenant une **station**. Il partait d'un tiers, en dur ; sur une coque
ronde la station *est* le dessin, et le bras s'échappant en avant, cette valeur posait la cabine à
hauteur des mâchoires. À 47 % le tube quitte le disque à peu près à sa plus grande largeur et la
cabine arrive le long de la fente, comme sur la référence.

![Faucon millénaire](docs/images/12-falcon.png)

Restait le dessus, et là encore ce n'était pas un réglage mal choisi : un disque **n'avait qu'un seul
profil**, celui qui monte en marches régulières du bord vers le sommet. C'est une soucoupe Starfleet.
Le disque d'un cargo est l'inverse — plat sur presque toute sa portée, avec le relief poussé vers
une **jante** au bord et un moyeu au centre. `Terrasses concentriques` dose l'escalier, `Jante` pose
la bande, et les deux ensemble font passer le dessus d'un champ de plaques sans hiérarchie à quelque
chose d'organisé : jante, nervures radiales, moyeu.

`Moyeu` complète la paire, et sa **forme suit les terrasses** plutôt que d'avoir son bouton propre :
c'est la même question posée au milieu de la coque. Le pont d'une soucoupe est un dôme en marches sur
une coque qui est elle-même un escalier ; celui d'un cargo est une plateforme plate sur un pont plat.
Et sous la jante court un **sillon sombre en creux** : une bande surélevée seule se lit comme une
coque qui s'épaissit au bord, ce qui la fait lire comme une jante est le trait d'ombre juste en
dedans, et sur une surface aussi plate rien d'autre n'en projette. Mesuré du bord vers le centre, le
pont donne 10 à la jante, 9 dans le sillon, 11-14 sur le champ plat, 19-20 sur le moyeu.

La densité de greebles suit la même logique et descend à 0,3. Ce n'est pas une économie de voxels :
la jante, les nervures et le moyeu **sont** l'organisation du vaisseau, et des greebles à la densité
qu'un cargo prendrait autrement les enterrent sous une couche uniforme de bric-à-brac.

Enfin `Longueur du bras` sépare la portée de la nacelle latérale de la taille de la cabine au bout —
la même coupure que pour les canons et pour la même raison : un seul bouton ne pouvait donner qu'un
moignon à petite cabine ou un long bras à cabine énorme, jamais le tube long et fin à petite cabine
anguleuse que porte le vaisseau pour lequel le style existe.

Le **banc** de tuyères, lui, est un style de moteur et non une variante cosmétique : il n'a pas de
nombre. Des tuyères rondes se lisent comme des moteurs parce qu'on voit qu'il y en a plusieurs ; un
banc se lit comme un seul parce qu'il traverse la coque, et lui donner un compte décrirait quelque
chose qui n'est pas là.

Les deux TIE ont demandé une planforme d'aile à part, `Panneaux`. Toutes les autres bâtissent une
surface sur laquelle le vaisseau vole, couchée dans l'horizontale ou près d'elle. Celle-ci est un
**mur** : les plaques sont verticales, tenues à distance de la coque par de courtes entretoises, et
aucune combinaison des autres n'y menait — une dérive sort du pont, et une aile à soixante degrés de
dièdre reste une aile inclinée, pas un panneau dressé à côté du vaisseau.

![TIE](docs/images/11-tie.png)

Le contour du panneau est **une seule famille de formes** plutôt que deux : couper les coins d'un
rectangle par une diagonale donne un carré à un bout de l'effilement, un hexagone au milieu et une
dague à l'autre. C'est toute la différence entre le chasseur et l'intercepteur, et elle coûte un
paramètre qui existait déjà au lieu d'un nouveau.

Deux autres choses manquaient, et aucune n'était un réglage mal choisi.

La **hauteur du panneau** était dérivée de sa corde et figée à un — raisonnement défendable, un
panneau étant à peu près carré dans son plan, et qui donnait un vaisseau avec toutes les bonnes
pièces aux bons endroits et exactement les mauvaises proportions : celui de la référence est trois
fois plus haut que profond.

Et la **sphère** est une forme de coque à part. Un fuseau à longueur, maître-bau et creux égaux en
a le contour et pas la forme : son profil n'est pas symétrique d'avant en arrière, et la section
porte une surélévation dorsale et une quille plus plate qui en font une goutte. Une bille de cockpit
n'a ni haut ni avant — c'est l'argument du cube, et il appelle la même réponse : les trois axes
dérivés de la longueur, l'enveloppe figée, et une section **circulaire** au lieu du trapèze chanfreiné
que prend toute coque allongée.

Le panneau lui-même se lit par son **cadre** : une plaque aussi plate n'a aucun relief propre pour
accrocher la lumière, donc ce qui la distingue d'une dalle est un cadre clair en saillie sur un
collecteur sombre en retrait, avec les croisillons en X que porte la référence.

L'oiseau de proie klingon a demandé huit réglages que le générateur n'avait pas, et ce sont eux qui
rendent la silhouette possible plutôt qu'approximative :

| Réglage | Ce qu'il permet |
|---|---|
| **Dièdre** | Faire plonger les bouts d'aile — la position d'attaque. La flèche déplace le bout vers l'arrière, jamais vers le bas |
| **Corde** et **effilement** | Une lame large qui garde sa largeur, au lieu d'un delta qui se ferme en pointe et fond dans la coque |
| **Épaisseur d'aile** | Une plaque. Elle suivait la hauteur de coque, si bien qu'élargir le corps épaississait les ailes avec lui |
| **Position d'aile** | Les attacher en arrière. C'était une variation de graine autour du milieu, et rien d'autre |
| **Ancrage d'aile** | Les planter sur le corps et non sur la tête — une tête de cette taille ne les tient pas |
| **Largeur des coques avant et arrière** | Une petite tête devant un corps large. L'inverse exact de la proportion Starfleet, qui était figée dans le code |
| **Longueur du col** | Séparer les deux coques jusqu'à ce que la jonction devienne un boom |

Le romulien reste construit pour ne pas lui ressembler : une coque unique, des **ailes delta** en
arrière et un dièdre plus doux, avec des nacelles warp dessous.

Le cube, lui, a demandé une forme de coque à part : `Cube` fixe ses trois arêtes depuis la longueur,
comme une soucoupe tire son diamètre de la sienne, et gèle l'enveloppe — pas d'ondes, pas de bruit,
pas de chanfrein de section.

Il a aussi demandé une passe de surface d'un genre nouveau. Toutes les autres trouvent leur surface
en demandant quel est le voxel le plus haut d'une colonne : réponse rapide et parfaitement suffisante
pour une coque qu'on regarde d'en haut, et aucune réponse pour ses flancs, son dessous et sa proue.
Ceux-là étaient plats parce que rien ne les avait jamais regardés — invisible sur un vaisseau, fatal
sur un cube dont cinq faces sont autant en vue que la sixième.

L'**encroûtement** parcourt donc des faces et non des colonnes : tout voxel plein ayant un voisin
vide est une face avec une direction, et on bâtit dessus — plaques, conduits, panneaux en creux
derrière un rebord, blocs en saillie, hublots. Rien n'est creusé : le relief vient de ce qu'on
ajoute, si bien que la passe ne peut ni percer une paroi mince ni détacher un morceau. Chaque motif
est décidé en hachant ses propres coordonnées plutôt qu'en tirant du générateur partagé, parce que
l'ordre de parcours d'un ensemble n'est pas une garantie du langage : à graine égale, deux
constructions doivent donner le même cube, et c'est vérifié.

| Univers | Silhouette | Ce qui la caractérise |
|---|---|---|
| Star Trek | Croiseur Starfleet | Soucoupe + coque d'ingénierie reliées par un col, nacelles warp sur pylônes en lame, déflecteur |
| Star Wars | Destroyer impérial | Coin plat à quille plate, passerelle tout à l'arrière, dômes senseurs |
| Star Wars | Chasseur X | Fuselage court, quatre ailerons en croix, canons en bout d'aile |
| Star Wars | Chasseur TIE | Bille de cockpit entre deux panneaux hexagonaux dressés de chant |
| Star Wars | Intercepteur TIE | Même bille, panneaux en dague inclinés vers l'avant |
| Star Wars | Faucon millénaire | Disque cargo à mandibules, cockpit déporté à tribord, banc de tuyères |
| Archétypes | Chasseur | Coque fine, ailes en flèche, verrière bulle |
| Archétypes | Cargo lourd | Corps cubique, tourelle massive, mât d'antenne |
| Archétypes | Catamaran | Deux coques parallèles reliées par des entretoises |
| Archétypes | Soucoupe | Disque à terrasses concentriques et nervures radiales |
| Archétypes | Anneau | Roue : bande annulaire, rayons, moyeu et fuseau axial — une station, sans propulsion |

Trois façons de laisser le hasard décider, du plus doux au plus brutal :

| | Ce qui bouge | Où |
|---|---|---|
| ↻ à côté de la graine | La graine seule : les greebles, et le placement fin des ailes et de la tour | Rail, section Graine |
| **Variante** | Les proportions, d'au plus 18 %, plus une graine neuve. Formes, styles et interrupteurs intacts | Vue 3D, en haut à gauche |
| **Vaisseau aléatoire** | Tout, silhouette comprise | Rail, en bas |

**Variante** est celle qu'on presse en boucle : elle donne un autre individu de la même classe, pas
un autre vaisseau. Les comptes (ponts, tuyères, tourelles) ne bougent que d'une unité — un chasseur
qui passerait de deux à six tuyères ne serait plus une variation de quoi que ce soit.

Le **Vaisseau aléatoire** tire l'ensemble des axes, en resserrant les choix incohérents : une coque
composée ne reçoit pas d'ailes, et ses deux coques ne sont pas tirées indépendamment, sans quoi on
obtient deux dalles partageant un col plutôt qu'un vaisseau.

### La roue

La forme de coque **Anneau** est une roue, pas un tore : des rayons traversent le trou et portent un
moyeu au centre — le noyau autour duquel la bande tourne. Nombre de rayons, présence et taille du
moyeu se règlent dans le panneau **Forme**, qui ne montre ces contrôles que pour une coque annulaire.

Un moyeu réclame au moins trois rayons et les impose s'il en manque : sans eux il serait détaché de
la bande, et le balayage de fragments le supprimerait purement et simplement — la case à cocher
n'aurait alors aucun effet visible.

Le contour d'un disque — soucoupe comme anneau — suit exactement son profil, sans l'ondulation que
les autres coques reçoivent : un cercle qui ondule n'en est plus un. Le diamètre vaut la longueur,
et le maître-bau ne s'applique pas.

Le nombre de tuyères descend à **zéro** : une station ne va nulle part, et lui en imposer une posait
une tuyère d'échappement sur quelque chose d'immobile. C'est ce que la silhouette Anneau demande.

**Une roue n'a pas de haut.** C'est ce qui la distingue d'un vaisseau, et les structures qui
supposent un dessus sont donc traitées à part sur une coque annulaire : pas d'arête dorsale, et la
tourelle de commandement n'est pas plantée sur la jante mais devient un **fuseau traversant le
moyeu**, sortant autant d'un côté que de l'autre, avec un feu identique à chaque extrémité. Le
plan de la roue reste ainsi un plan de symétrie.

## Forme libre

Les onze planformes sont chacune un parti pris sur ce qu'est une coque. La douzième, **Libre**, n'en
prend aucun : le contour n'est plus un préréglage mais **deux courbes tracées à la main**, dans le
panneau **Forme**.

- **Plan — demi-largeur** : la coque vue de dessus, proue à gauche.
- **Profil — demi-hauteur** : la même vue de côté.
- **Creux — demi-largeur intérieure** : le vide au milieu, sur la même échelle que le plan, qui est
  redessiné en trait fin derrière pour qu'on voie ce qu'il reste de matière entre les deux.

Neuf points par courbe, régulièrement espacés de la proue à la poupe, qui ne se déplacent que
**verticalement**. C'est une propriété du modèle et non une limitation de l'éditeur : les stations
étant fixes, deux points ne peuvent pas se croiser, la courbe reste une fonction de la position le
long de la coque, et aucun geste n'a jamais à être refusé en cours de route. Entre les points, la
coque suit une spline.

`1` vaut le maître-bau (ou le creux) entier : les curseurs de dimensions continuent donc de donner
l'échelle, les courbes ne donnent que la forme. `0` ferme la coque — au milieu du vaisseau, la
fermeture est rattrapée automatiquement, sinon la proue se détacherait et le balayage de fragments
la supprimerait.

Deux courbes pour l'enveloppe et pas une seule, pour la raison qui sépare un coin d'un fuseau : le
premier s'évase latéralement en restant plat, le second gonfle dans les deux axes à la fois, et une
courbe unique ne peut pas dire lequel des deux on veut.

La troisième est le **creux**, et c'est elle qui rend la forme libre capable de tout ce que les
formes nommées savent faire. Un contour seul ne décrit qu'une **lentille pleine** : pas de fente
entre deux mandibules, pas d'anneau, pas de proue fendue. Chaque planforme qui a un trou l'a parce
qu'elle le déclare, et jusqu'ici la forme libre n'avait aucun moyen de le demander — les mâchoires
du Faucon n'étaient atteignables que parce que `Disque fendu` les code en dur.

Le creux est **absolu**, pas une fraction du contour, contrairement aux formes nommées. Une fraction
constante sur un contour qui se referme dessine un V — c'était exactement le défaut des mâchoires du
Faucon — et deux lignes tracées parallèles doivent sortir parallèles. Passer d'un `Disque fendu` ou
d'un `Anneau` à `Libre` recopie donc aussi son trou, converti sur cette échelle.

**Choisir « Libre » recopie d'abord la forme affichée.** Le premier geste sur une coque libre doit
être de déformer une courbe, pas d'en construire une depuis une ligne plate — et c'est le seul
moment où la forme d'origine est encore connue. Le bouton **REPRENDRE « … »** y revient à tout
moment, en nommant la forme concernée.

Ce qui est dessiné est **pris tel quel** : c'est la seule forme dont la graine ne fait pas onduler
l'enveloppe. Une courbe qui reviendrait visiblement différente de celle affichée rendrait l'éditeur
inutile quoi qu'elle fasse au vaisseau. La graine continue en revanche de piloter tout le détail de
surface, et le creux comme la platitude de quille s'appliquent par-dessus, exactement comme sur
n'importe quelle autre coque : ce qui est exact, c'est le contour, pas la section.

Tout le reste du générateur ignore la différence. Terrasses, col, ailes, nacelles, tourelles,
canons, passe de détail et balayage de fragments travaillent déjà sur l'enveloppe **réelle** et non
sur la forme nommée — une coque dessinée entre par la même fonction que les onze autres. Une coque
secondaire réglée sur `Libre` reprend les deux mêmes courbes, à sa propre taille.

## Sculpter à la main

Les courbes libres décrivent encore une **famille** de coques. Ce qu'aucun réglage n'atteindra
jamais, c'est l'antenne de *ce* vaisseau-là : le générateur sait faire des sortes de choses, et un
dernier détail n'en est pas une. Le bouton **✎ SCULPTER**, sous la vue, donne une brosse.

![Sculpture](docs/images/13-sculpt.png)

Trois outils : **Poser** met un voxel contre la face visée — la convention de tous les jeux de blocs,
et la seule qui permette de construire vers l'extérieur sans viser le vide ; **Effacer** retire le
voxel visé ; **Peindre** ne change que la matière, et c'est le seul outil qui ne peut rien casser.
Sept matières, celles que connaît le mailleur : coque, creux, plaque, marquage, hublot, lueur,
verrière. Un hublot n'est pas du bardage d'une autre couleur — il éclaire.

Pendant la sculpture, **le clic gauche appartient à la brosse** et l'orbite passe au clic droit ;
l'orbite automatique est suspendue, parce que viser un voxel sur une cible qui tourne n'est pas
quelque chose que l'on choisit. Un repère ambré montre la case où la brosse agirait avant qu'on
clique, et le vaisseau ne se recadre plus entre deux gestes.

Le **miroir** est actif par défaut : le vaisseau est symétrique par construction, et une retouche
d'un seul côté ne se lit pas comme une asymétrie voulue mais comme un oubli — invisible depuis le
côté où l'on travaille. Il appartient au calque, donc il est enregistré avec le design.

Un **geste entier vaut une retouche** : un glissé pose une seule étape d'annulation et déclenche un
seul remaillage, au relâchement. Pendant le geste, les voxels sont dessinés en surimpression pour
que le retour soit immédiat sans attendre le maillage.

L'interrupteur **Rectangle** change le geste plutôt que l'outil : un glissé pose un rectangle au lieu
d'une traînée, dans le plan de la face d'abord cliquée. Un modificateur et non un quatrième outil,
parce que c'est ce qui le rend utile — un rectangle à poser est une plaque, un rectangle à effacer
est une fente, un rectangle à peindre est un marquage. Trois choses de plus pour un seul
interrupteur. La brosse devient alors l'**épaisseur** : de combien la plaque déborde de la face, ou
de combien la fente y entre.

Le rectangle est reconstruit entier à chaque mouvement, jamais accumulé : il est défini par deux
coins et rien d'autre, donc revenir en arrière doit le **rétrécir** — mesuré, 284 retouches en le
tirant en grand contre 148 en revenant à mi-course. Et il se calcule contre le **plan** de la face,
pas contre le vaisseau : une plaque qui s'arrêterait là où le rayon cesse de trouver des voxels ne
serait pas un rectangle, seulement la silhouette de ce qu'il y a derrière.

`Ctrl+Z` annule, `Ctrl+Y` rétablit. L'annulation ne couvre que la sculpture, délibérément : chaque
réglage est un curseur que l'on peut remettre où il était en le regardant, alors qu'un voxel effacé
ne laisse rien à l'écran qui dise où il était. Elle couvre en revanche la perte du calque : une
silhouette, un vaisseau aléatoire ou un design ouvert remplacent tous les paramètres — ce qui est
correct, les coordonnées d'une sculpture ne veulent rien dire sur une autre coque — et une seule
pression rend ce qui vient d'être retiré.

Le lancer de rayon se fait **sur la grille de voxels**, pas sur le maillage. Le modèle affiché est
une surface fusionnée par matériau où l'identité des voxels a disparu : un test sur lui rendrait un
point posé exactement sur une frontière de case, c'est-à-dire l'unique endroit où arrondir revient à
tirer à pile ou face. La grille, elle, sait encore. Le trajet est le classique Amanatides–Woo, borné
d'abord à la boîte du vaisseau — ce qui le rend à la fois exact et à peu près gratuit : 20 000 rayons
en 3 ms.

### Importer un maillage

**IMPORTER UN MAILLAGE**, dans le même panneau, lit un fichier glTF, OBJ, STL, PLY ou OFF, le
voxelise et le pose sur le pont. Deux curseurs suffisent à le viser : sa **taille**, rapportée à la
longueur du vaisseau, et sa **station**, de la proue à la poupe. La pièce se pose sur la surface
qu'elle trouve — le pont est relu sous toute son empreinte et non en un seul point, sinon une coque
fendue l'enterrerait au fond de sa fente.

Lire ne coûte presque rien : la bibliothèque qui écrit déjà les exports du projet les relit, et les
autres formats sortent des lecteurs que HelixToolkit transporte depuis le premier viewport. Mesuré :
15 076 triangles lus en 292 ms, voxelisés en 20 ms.

La voxelisation se fait en deux temps, et c'est le second qui compte. Tramer les triangles donne une
**coquille** — correcte, et creuse : chaque face intérieure est exposée, le maillage double, et une
coupe montre un modèle en papier. Le remplissage inonde l'**extérieur** de la boîte englobante et
garde tout ce que l'inondation n'a pas atteint : ni nombre d'enroulement, ni parité de rayon, ni
hypothèse sur le sens des faces. Sur la même sphère, 2 510 voxels de coquille contre 7 775 remplis.
Un cube OBJ de douze triangles ressort en 13³ exact.

Cela suppose le maillage **fermé**. Un trou dans la surface laisse l'inondation entrer et la pièce
revient creuse — correctement creuse, rien n'a été inventé, mais pas ce que voulait dire la personne
qui l'importait. C'est signalé plutôt que caché.

**L'import entre avant les passes de surface**, et c'est le choix qui décide de tout. Un calque de
sculpture entre en dernier et rien ne le touche : c'est ce qu'il faut pour un mât dessiné à la main,
qui doit sortir comme il a été tracé. Une pièce importée est censée faire *partie* du vaisseau, donc
elle entre assez tôt pour être bardée, cousue et éclairée avec le reste. Mesuré sur la même pièce :
245 voxels repris par la passe de détail en import, **zéro** en calque de sculpture.

Elle est en revanche exemptée du balayage de fragments — vérifié, 7 775 voxels sur 7 775 survivent à
huit voxels d'écart de la coque. Le balayage ne peut pas distinguer une pièce posée à l'écart d'une
passe qui a mal tourné, alors on le lui dit.

Le fichier de design porte les voxels et non le chemin du fichier source : 7 775 voxels tiennent en
14 ko grâce au codage par plages, et un design rouvert sur une machine qui n'a jamais vu le maillage
d'origine reconstruit le même vaisseau. Les deux curseurs, eux, ne restent vivants que tant que la
source est chargée.

### Indiquer le haut et le bas

Le sens dans lequel un maillage arrive est ce qui a le plus de chances d'être faux : glTF dit Y en
haut, et assez d'exportateurs en décident autrement pour qu'une pièce couchée sur le flanc soit le
cas courant plutôt que l'exception.

Trois touches — **BASCULER**, **PIVOTER**, **ROULER** — donnent chacune un quart de tour autour d'un
axe **du vaisseau**, et **REMETTRE** repose le modèle tel que son auteur l'a laissé.

Une touche par axe plutôt qu'un choix de « quel axe du modèle est en haut », et c'est tout l'écart
d'ergonomie : personne ne sait dans quel sens son fichier a été construit. Ce qu'on a, c'est une
pièce à l'écran qui est de travers. On appuie sur celle qui la redresse, on regarde, on recommence
si besoin. Quatre appuis sur n'importe laquelle ramènent au point de départ, donc rien n'est jamais
coincé — et le bandeau rappelle en clair quel axe du modèle se retrouve en haut.

Les trois touches atteignent **exactement les 24 orientations** possibles sans incliner l'objet, ni
une de plus ni une de moins ; vérifié par parcours exhaustif. Aucune n'est un **miroir** — leur
déterminant vaut +1 — donc une coque importée ne peut pas revenir inversée, ce qui serait un autre
vaisseau.

Vingt-quatre et pas une rotation libre, délibérément : le maillage est sur le point d'être tramé
dans une grille cubique, et une coque tournée de trente degrés revient avec des escaliers sur chaque
face qui était plane dans le modèle. La liberté coûterait exactement ce pour quoi on importait.

L'orientation est stockée en **entiers** — « le X du vaisseau est le moins Z du modèle » — et non en
matrice de flottants, qui dériverait après quelques dizaines d'appuis et finirait par tramer une
coque à une fraction de degré du carré.

Une version antérieure offrait une seule case, « Source Z-haut ». Elle couvrait ce cas-là et rien
d'autre : un modèle couché sur le flanc, ou tourné vers l'arrière, ou simplement à l'envers, n'avait
aucune réponse.

### Un vaisseau entier plutôt qu'une pièce

**IMPORTER**, dans la barre du haut, ne pose rien sur le vaisseau : il **remplace** le vaisseau. Rien
n'est engendré, aucune structure n'est assise, aucune passe de surface ne tourne — le maillage *est*
le vaisseau. Il est à côté d'**OUVRIR** et pas dans le panneau de sculpture parce que c'est le même
genre d'acte : ça décide de quel vaisseau on parle.

Le prix est assumé : **tous les réglages de forme cessent de vouloir dire quoi que ce soit**. Le
curseur de longueur bouge encore et ne bouge plus rien — vérifié, doubler la longueur laisse le
maillage au triangle près. Un bandeau le dit, à l'endroit où le vaisseau se trouve, parce que la
moitié de l'interface vient de s'arrêter en silence.

**Les épingles disparaissent.** Elles désignent l'endroit où un groupe de réglages s'accroche, et un
vaisseau venu d'un fichier n'a aucun réglage à accrocher ; les pointer sur l'origine serait pire que
de ne rien montrer. Mesuré : six épingles avant l'import, zéro pendant, six de nouveau au retour.

La **livrée continue de s'appliquer**, elle, parce que la couleur se décide au maillage et non à la
construction. C'est le seul étage du générateur qui survit à l'import, et ce n'est pas un hasard :
c'est le seul qui ne suppose rien sur la façon dont la grille a été obtenue.

Un curseur de **définition** décide des voxels sur le plus grand côté. Il part à 96, la longueur du
chasseur par défaut, et le nombre monte au **cube** : la même forme pleine à 110 mesurait 1,37 M de
voxels. Au-delà d'environ 900 k, l'application le dit plutôt que de laisser attendre sans explication.

**REVENIR AU GÉNÉRATEUR** rend la main aux paramètres, et choisir une silhouette fait la même chose
— « construis-moi ce vaisseau » et « le vaisseau est ce fichier » ne peuvent pas être vrais en même
temps.

### La sculpture suit le vaisseau

Tous les autres réglages sont des proportions : ils s'adaptent quand le vaisseau change de taille.
Une retouche, elle, est un voxel à une coordonnée absolue — allongez la coque et l'antenne posée sur
la proue reste suspendue dans le vide devant elle.

Le calque retient donc **où étaient les huit ancres** au moment où ses coordonnées étaient justes,
et chaque retouche est relue par rapport à celle dont elle est la plus proche. Bouger la longueur
déplace l'ancre de poupe ; la retouche posée là-bas se déplace d'autant.

Une seule ancre par retouche, pas une moyenne : un détail appartient à une pièce. Une antenne sur la
passerelle doit suivre la passerelle quand le curseur de tourelle la recule, et pas parcourir une
fraction pondérée du chemin pour finir sur la coque entre les deux.

Mesuré sur un chasseur étiré de 14 à 26 : l'ancre de poupe recule de 80 voxels, le hublot posé
dessus recule de 80 voxels, le mât de proue reste sur la proue, et rien ne reste à l'ancienne place.

Ce n'est pas parfait et ne peut pas l'être : une coque qui s'épaissit finit par recouvrir ce qui
était posé dessus. Ces voxels-là sont **signalés en rouge** pendant la sculpture et comptés dans le
panneau — un voxel dont les six voisins sont pleins est à l'intérieur du vaisseau, où rien ne peut le
voir, et **RETIRER LES ENFOUIES** les enlève d'un coup annulable. C'est le seul reste que l'on puisse
nommer sans deviner l'intention : une retouche restée à l'écart de la coque est peut-être une erreur
et peut-être un mât — le calque existe en partie pour qu'un mât soit possible — alors qu'un voxel que
personne ne peut regarder n'est ni l'un ni l'autre.

Un calque écrit avant que l'ancrage existe, ou rédigé à la main sans ancres, est **pris à la
lettre** : c'est ce qu'il voulait dire quand il a été écrit. Les huit ancres ou aucune, jamais un
sous-ensemble — une sculpture qui suivrait à moitié serait plus déroutante qu'une qui ne suit pas.

Enfin, **la coque n'est pas régénérée entre deux coups de brosse**. La sculpture change ce qui est
posé par-dessus, jamais la coque, donc celle-ci est gardée en cache : un coup de brosse coûte le
maillage seul. Mesuré, croissance contre maillage : 81 ms contre 122 sur un chasseur, 792 contre
1249 sur un destroyer impérial.

## Naviguer dans la vue 3D

La barre en haut de la vue donne le cadrage et les angles :

- **Recadrer** cadre le vaisseau entier sans changer l'angle.
- **Centrer** le ramène au milieu sans changer la distance.
- **Proue**, **Poupe**, **Bâbord**, **Tribord**, **Dessus**, **3/4** posent l'angle *et* recadrent.

À la souris : glisser pour tourner, molette pour zoomer **vers le pointeur**, bouton du milieu pour
déplacer. L'orbite tourne autour du vaisseau et non de l'origine du monde — sur un destroyer
impérial, celle-ci tombe à peu près sur la proue.

Le glissement fait tourner le vaisseau **à plat, sur sa verticale**, comme un plateau tournant.
Helix suppose de lui-même que le haut du monde est +Z ; tout est bâti ici +Y vers le haut, et laissé
tel quel un glissement horizontal faisait rouler le vaisseau autour de son axe proue-poupe et
couchait l'horizon, sans qu'aucun autre glissement ne le redresse. Les vues studio et planche
partagent la correction.

Le cube de navigation, en bas à droite, est lettré pour un vaisseau et non pour une pièce :
**AV** et **AR** pour l'avant et l'arrière, **BB** et **TB** pour bâbord et tribord, **HT** et
**BS** pour le dessus et le dessous. Sa face « avant » d'origine regardait le long de +Z,
c'est-à-dire la poupe : elle proposait l'arrière à qui cliquait sur l'avant. Deux caractères par
face, parce que Helix dessine l'étiquette à taille fixe sur une face de 25 unités et que tout ce
qui dépasse déborde — « Poupe » mesure 53 et s'affiche « oupi ».

La grille, enfin, est redevenue un sol. Son orientation par défaut la posait dans le plan XY,
c'est-à-dire debout : un mur qui traversait le vaisseau au lieu d'un pont sous lui, et rien à quoi
rapporter la rotation de la vue.

## Rendu studio

Une seconde fenêtre reconstruit sa propre géométrie depuis la grille de voxels, pour cuire ce que
la vue principale ne peut pas montrer : **occlusion ambiante** par voxel, **ombres portées** par
lancer de rayon, et un **halo composité** en passe séparée.

La vue tourne d'elle-même, et la main reste prioritaire : la rotation automatique relit où se trouve
la caméra avant d'avancer d'un cran, donc un glissement, un zoom ou une prise de hauteur sont gardés
et la rotation repart de là. Auparavant elle recalculait sa position toutes les trente millisecondes
et effaçait le geste en cours.

![Rendu studio](docs/images/04-studio.png)

### Régler la lumière

L'interrupteur **Lumière** ouvre le panneau du trois-points. Quatre réglages, et les valeurs de
départ sont exactement l'éclairage que le studio a toujours produit :

- **Azimut** tourne le rig entier autour du vaisseau. La lampe de remplissage reste opposée à la
  principale et le contre-jour reste derrière : c'est une poignée, pas trois lampes à replacer.
- **Hauteur** monte ou descend la lampe principale seule. En dessous de zéro elle éclaire par en
  dessous, ce qui creuse la coque au lieu de la poser.
- **Intensité** est la force des trois lampes sans l'ambiante : c'est l'écart entre la face
  éclairée et la face d'ombre. À zéro il ne reste que l'ambiante et le vaisseau devient plat.
- **Luminosité** est l'exposition de l'image entière, ambiante comprise.

Les lampes sont gardées et réorientées sur place. Bouger un curseur ne refait pas la géométrie, donc
l'image suit la poignée pendant qu'on la tire, sans repasser par l'occlusion ambiante ni les ombres
portées — plusieurs secondes sur un gros vaisseau.

## Rendu physique

Le bouton **RENDU PHYSIQUE** du studio lance un **lancer de chemins** depuis l'angle affiché. Là où
la vue interactive approche l'éclairage, celui-ci le calcule : ombres douces, lumière qui rebondit
d'une surface à l'autre, et hublots et tuyères qui éclairent réellement la tôle autour d'eux au lieu
d'être seulement lumineux.

![Rendu physique](docs/images/07-path-traced.png)

Le lancer de chemins part du même trois-points que la vue rasterisée : les deux moteurs ne
partagent rien d'autre — l'un approche la lumière, l'autre l'intègre — mais ils s'accordent sur d'où
elle vient, sinon appuyer sur le bouton changerait le sujet en même temps que la méthode.

**Luminosité** est le seul des quatre réglages qu'un rendu en cours accepte. C'est l'exposition au
développement de l'image, pas un terme du calcul : elle est appliquée à la passe suivante et tous
les échantillons déjà accumulés restent bons. Les trois autres changent ce qui est intégré, donc le
rendu est abandonné plutôt que mêlé au précédent.

L'image s'affine tant qu'on la laisse tourner. Elle est utilisable en une ou deux secondes, et le
grain décroît en 1/√échantillons — chaque division du bruit par deux coûte quatre fois plus de
temps, ce qui est toute l'économie d'un lancer de chemins. Le compteur en bas de fenêtre indique où
en est la convergence ; **⬇ PNG** enregistre l'image telle qu'elle est à cet instant.

Trois choses valent d'être sues :

- Le rendu appartient à **un point de vue fixe**. Toucher la vue l'abandonne, plutôt que de le
  laisser finir l'image d'un endroit où la caméra n'est plus.
- Le ciel sert de lumière d'ambiance, mais **n'est pas peint derrière le vaisseau** : le canal alpha
  porte la couverture, si bien que l'image se pose sur le décor du studio au lieu de le recouvrir.
- Les couleurs viennent de la même source que l'export `.glb`, donc une image tracée et un fichier
  livré à Unity ne peuvent pas être en désaccord sur la livrée.

## Planche de présentation

Depuis le studio, la planche assemble une vue héroïque et quatre élévations orthographiques, plus la
palette et les dimensions en voxels. Elle s'enregistre en PNG rendu au double de sa taille écran —
la géométrie voxel n'est faite que d'arêtes franches à fort contraste, le pire cas pour l'aliasing.

![Planche](docs/images/05-sheet.png)

## Détail : les canons en bout d'aile

Quatre canons sur une aile en croix, deux sur une aile pleine ou une paire d'ailerons, museau
émissif à l'avant et collier sombre à la jonction. Le calibre est plafonné par l'écart réel entre
les bouts : sans cela, un gros calibre sur une petite coque ne donne pas des canons plus gros mais
un bloc unique.

![Canons](docs/images/06-cannons.png)

**L'alésage et la portée sont deux réglages.** Ils n'en faisaient qu'un, au motif qu'ils ne sont pas
indépendants sur une vraie arme et qu'un long fût fin à côté d'un court et gros se lit comme une
erreur. C'était faux là où ça gênait le plus : les disrupteurs d'un oiseau de proie sont longs et
fins, et tout réglage qui les allongeait en faisait des massues. Une proportion qui a l'air d'une
faute est à l'utilisateur de l'éviter, pas au générateur de l'interdire.

![Proportions de canon](docs/images/09-cannon-proportions.png)

*À gauche gros et court, au milieu le réglage klingon, à droite très long et fin — mêmes ailes dans
les trois cas.*

## Livrées

Une silhouette ne repeint jamais le vaisseau : la graine et les quatre couleurs appartiennent à
l'utilisateur, et un bouton qui referait la coque **et** la peinture serait un bouton de remise à
zéro sous un autre nom. Restait le manque symétrique — choisir les quatre couleurs d'un vaisseau
klingon une pastille à la fois, dans une palette qui n'avait ni vert ni rouge.

Le panneau **LIVRÉE** offre donc dix schémas complets en un clic, chaque vignette montrant ses
quatre couleurs à la fois : la coque en fond, l'accent en bande, la verrière en coin sombre et la
tuyère en point lumineux.

![Livrées](docs/images/10-liveries.png)

Sous les schémas, chaque canal a désormais **sa propre palette**. Une seule liste servait les
quatre, si bien que trois quarts de chaque rangée n'avaient aucun sens à cet endroit : un presque
noir est une teinte de verrière et jamais un blindage, un cyan vif est une tuyère et jamais une
coque. Et sous chaque palette, un champ **hexadécimal** — le même `#RRGGBB` que dans un fichier de
design, donc une livrée se copie à la main entre les deux.

Trois propriétés d'une livrée ne sont pas affaire de goût et sont vérifiées : la verrière doit être
nettement plus sombre que la coque, sans quoi elle se lit comme un trou ; la tuyère ne doit pas être
noire, sinon elle ne passe pas pour une lampe même en émettant ; et l'accent ne doit pas être
exactement la couleur de la coque, sinon le marquage n'existe pas. Le contraste, lui, est mesuré et
rapporté sans être jugé : le cube borg et le vaisseau furtif sont monochromes exprès.

## Enregistrer et rouvrir un design

**ENREGISTRER** et **OUVRIR**, dans la barre du haut, écrivent et relisent un fichier `.ship.json`.

Ce qui est enregistré, ce sont les **réglages**, pas le maillage : une paire de kilo-octets au lieu
des mégaoctets de géométrie qu'ils produisent. Tout ce qui suit étant déterministe à partir des
paramètres et de la graine, le fichier qui reconstruit le vaisseau à l'identique est aussi celui
qu'on peut lire, comparer et modifier à la main.

```json
{
  "Format": "shipdesign.design",
  "Version": 1,
  "Designation": "FTR-3291",
  "Parameters": {
    "HullShape": "Dart",
    "Length": 14,
    "Beam": 3.2,
    "HullColor": "#D2D9DE",
    "AccentColor": "#2F66AD"
  }
}
```

Une coque [libre](#forme-libre) y ajoute ses deux courbes, en tableaux de nombres — assez lisibles
pour être ajustés à la main, et acceptés en retour avec n'importe quel nombre de points :

```json
    "HullShape": "Custom",
    "CustomWidthProfile": [0, 0.3, 1, 1, 0.2, 0.2, 0.55, 0.9, 0.9],
    "CustomHeightProfile": [0.2, 0.4, 0.6, 0.7, 0.7, 0.7, 0.8, 1, 1]
```

Les énumérations sont écrites **par leur nom** et les couleurs en hexadécimal, pour deux raisons
concrètes : insérer plus tard une forme de coque au milieu de la liste ne doit pas transformer
silencieusement tous les darts enregistrés en wedges, et une livrée doit se relire d'un coup d'œil.

Le lecteur est délibérément tolérant, parce qu'un fichier peut avoir été écrit par une autre version
ou édité à la main :

| Ce que contient le fichier | Ce qui se passe |
|---|---|
| Un réglage absent | Il garde sa valeur par défaut |
| Un réglage inconnu | Il est ignoré |
| Une valeur d'énumération inconnue | Retour au défaut, signalé dans la barre d'état |
| Une valeur hors limites | Ramenée dans la plage, signalée |
| Un point de profil illisible | Ramené à 0, signalé ; le reste de la courbe est conservé |
| Une retouche illisible | Ignorée, signalée ; le reste du calque est conservé |
| Un calque démesuré | Tronqué à deux millions de voxels, signalé |
| Un JSON qui n'est pas un design | Refusé, avec la raison |

### Le calque d'édition

Un design peut porter des **retouches à la main** : des voxels posés, effacés ou repeints par-dessus
le vaisseau engendré. Elles vivent dans un calque à part, `Edits`, et non dans une grille modifiée —
les paramètres restent la description du vaisseau, tous les curseurs continuent de fonctionner, et
le fichier reste quelques kilo-octets de réglages.

```json
"Edits": {
  "Mirror": true,
  "Reference": {
    "Bow": "0,0,1", "HullMid": "13,0,47", "Wing": "53,0,77", "Engine": "0,0,92",
    "Cockpit": "0,7,26", "Tower": "0,13,36", "Nacelle": "27,-6,52", "Surface": "5,12,67"
  },
  "Voxels": {
    "Hull": ["0,21..32,40", "12,4,30..46"],
    "Removed": ["5,9,12..14"]
  }
}
```

`Reference` est la position des huit ancres au moment où les coordonnées ci-dessous étaient justes ;
c'est ce qui permet à la sculpture de suivre le vaisseau quand un curseur bouge. Sans elle, les
coordonnées sont prises à la lettre.

Une entrée est `x,y,z`, avec une plage `..` sur **une** des trois coordonnées : un mât, un longeron
et une rangée de hublots sont le même geste selon des axes différents, et chacun tient sur une
ligne. `Removed` efface au lieu de poser. `Mirror` rejoue chaque retouche en X négatif — actif par
défaut, parce que le vaisseau est symétrique par construction et qu'une retouche d'un seul côté ne
se lit pas comme une asymétrie voulue mais comme un oubli, invisible depuis le côté sur lequel on
travaille.

Le calque est appliqué **en tout dernier**, après le balayage de fragments. C'est la raison d'être
d'un calque plutôt que d'une passe de plus : le balayage supprime ce qui ne touche pas la coque, et
un mât dessiné à l'écart est exactement ce qu'il supprimerait. En contrepartie les passes de surface
sont déjà passées, donc un voxel posé est du bardage nu — ce que le générateur sait faire, c'est
décorer ; ce calque est là pour ce qu'il ne sait pas faire.

Un fichier qui porte un calque est écrit en **version 2**, les autres restent en version 1. C'est le
premier changement qu'un lecteur plus ancien ne peut pas absorber tout seul : il ignorerait le
calque comme il ignore n'importe quelle propriété inconnue, et reconstruirait un vaisseau différent
sans rien signaler.

Le calque se remplit à la brosse (voir [Sculpter à la main](#sculpter-à-la-main)) mais reste
rédigeable à la main. Les coordonnées sont celles de la grille de voxels, l'origine au centre du
vaisseau, X vers tribord, Y vers le haut, Z vers la poupe.

C'est autre chose que l'export `.glb` : celui-ci écrit la géométrie pour Unity et ne se rouvre pas
ici. Le design se rouvre et se modifie ; le `.glb` se consomme.

## Exporter vers Unity

- **Exporter .glb** — le maillage seul. Il s'importe par glisser-déposer dans `Assets/`.
- **Bundle Unity** (depuis le studio) — un dossier contenant le `.glb`, le shader URP
  `VoxelShipURP.shader`, les matériaux `.mat` avec leurs `.meta`, un `materials.json` et un
  `LISEZMOI.md`.

L'occlusion ambiante et la variation de teinte par bloc voyagent dans l'attribut `COLOR_0` du glTF,
comme un multiplicateur RVB ; le shader fourni fait `albedo.rgb *= vertex`. Sans lui, le maillage
s'affiche correctement mais à plat.

## Utiliser le générateur sans l'interface

`ShipDesign.Core` est un `net7.0` ordinaire, sans aucune dépendance WPF — utilisable tel quel depuis
une CLI, un test ou un pipeline.

```csharp
using ShipDesign.Core.Procedural;

var p = new ShipParameters
{
    HullClass = HullClass.Cruiser,
    HullArrangement = HullArrangement.Composite,
    HullShape = HullShape.Saucer,
    Length = 24f,
    Beam = 6f,
    Depth = 2.4f,
    Nacelles = true,
    NacelleMount = NacelleMount.Secondary,
    NacelleStyle = NacelleStyle.Warp,
    Seed = 3291,
};

// Le modèle glTF complet.
ProceduralShipBuilder.Build(p).SaveGLB("croiseur.glb");

// Ou la grille de voxels brute, avant tout maillage.
var grid = ProceduralShipBuilder.BuildVoxels(p, out var anchors);
Console.WriteLine($"{grid.Voxels.Count} voxels, proue à {anchors.Bow}");
```

Une silhouette s'applique à un jeu de paramètres existant sans écraser la graine ni les couleurs :

```csharp
ShipSilhouette.All.First(s => s.Name == "Chasseur X").ApplyTo(p);
```

## Architecture

```
src/ShipDesign.Core/Procedural/     net7.0, sans WPF
  VoxelShipGrower.cs                le générateur : une passe par pièce
  VoxelGrid.cs / VoxelMaterial.cs   la grille et sa palette de matériaux
  VoxelMesher.cs                    maillage par faces visibles vers glTF
  VoxelAmbientOcclusion.cs          occlusion par coin, façon Minecraft
  VoxelShadowCaster.cs              ombres portées par lancer de rayon
  VoxelTint.cs / ColorMath.cs       variation de teinte par bloc
  HullShape.cs                      les douze planformes et leurs profils
  HullProfile.cs                    une courbe de coque dessinée à la main
  ShipEditLayer.cs                  les retouches posées sur le vaisseau engendré
  VoxelRay.cs                       quel voxel le pointeur vise, et par quelle face
  MeshVoxeliser.cs                  triangles -> voxels, coquille puis remplissage
  MeshFile.cs                       lecture glTF vers triangles
  MeshOrientation.cs                les 24 façons de poser un modèle importé
  ShipParameters.cs                 tous les réglages
  ShipSilhouette.cs                 les huit préréglages
  ShipAnchors.cs                    où chaque groupe de réglages s'accroche
  ProceduralShipBuilder.cs          point d'entrée
  UnityBundleExporter.cs            .glb + shader + .mat + .meta

src/ShipDesign.App/                 net7.0-windows, WPF + HelixToolkit
  MainWindow.xaml(.cs)              rail, vue 3D, épingles, cadrage
  ParameterPanels.xaml              les huit panneaux ancrés
  Controls/HullProfileEditor.cs     l'éditeur de courbe du panneau Forme
  Sculpting/SculptController.cs     la brosse : pointeur, aperçu, gestes
  Sculpting/MeshImport.cs           OBJ, STL, PLY, OFF via HelixToolkit
  StudioWindow / SheetWindow        rendu studio et planche
  Rendering/                        maillage studio, palette, bloom
```

`VoxelShipGrower` est le cœur : `Grow` enchaîne les passes — remplissage des coques, structures de
disque, terrasses, col, déflecteur, arête dorsale, ailes, canons, nacelles, tourelle, moteurs,
cockpit, détail de surface, tourelles d'armement — puis termine par un balayage qui supprime tout ce
qui n'est pas connexe au corps principal. Ce balayage est un filet de sécurité assumé : une douzaine
de passes posent chacune leur structure, et « cette pièce touche la coque » s'est révélé faux de
plusieurs manières différentes.

La résolution est fixée par `VoxelShipGrower.VoxelSize` (0,15 unité). Le passage voxel → monde est
une simple multiplication, sans aucune transformation intermédiaire.

## Pourquoi des voxels

Une coque lissée obtenue par révolution donne un fuselage d'avion : un langage aérodynamique qui n'a
pas de sens dans le vide, et qui ne correspond pas au space opera. Les versions antérieures
construisaient des sections en octogone chanfreiné ; la grille de voxels les a remplacées parce
qu'elle donne gratuitement ce qu'il fallait sinon fabriquer — des arêtes franches, une lecture
« assemblé par blocs », un détail de surface qui se pose par simple écriture de voxels, et une
occlusion ambiante qui se calcule sur le voisinage plutôt que sur une soupe de triangles.

## Étendre le générateur

- **Nouveau réglage** : ajouter une propriété à `ShipParameters`, la lire dans la passe concernée,
  et exposer une propriété correspondante dans `MainViewModel` (qui appelle `Rebuild()`). Le
  clonage pour le thread de travail et la copie par les silhouettes passent tous deux par la
  réflexion : un paramètre ajouté est pris en compte sans que personne ait à y penser.
- **Nouvelle forme de coque, style d'aile, de moteur…** : ajouter la valeur à l'enum et le cas dans
  la passe. Les sélecteurs de l'interface itèrent sur `Enum.GetValues<T>()` et se mettent à jour
  seuls ; penser au libellé français dans
  [EnumLabelConverter](src/ShipDesign.App/Converters/EnumLabelConverter.cs).
- **Nouvelle silhouette** : une entrée dans `ShipSilhouette.All`, préfixée par son univers. Les
  univers sont de simples chaînes (`ShipSilhouette.StarTrek`, `StarWars`, `Archetypes`, ou
  n'importe quelle autre) et les groupes du rail sont dérivés de la liste : ajouter une silhouette
  dans un univers encore inexistant fait apparaître son pli tout seul, sans rien déclarer ailleurs.

  ```csharp
  Of("Babylon 5", "Croiseur Whitestar",
     "Coque organique effilée, ailes portantes vers l'avant",
     p => { p.HullShape = HullShape.Dart; /* ... */ }),
  ```
- **Nouvelle pièce** : une passe dans `VoxelShipGrower`, appelée depuis `Grow`. La seule règle qui
  compte est de l'asseoir sur la surface **réelle** (`TopFilledY`) et non sur l'enveloppe : la
  ligne de pont de l'enveloppe et la surface sur laquelle une structure repose ne sont pas à la
  même hauteur dès que la coque est chanfreinée ou creuse.

## Ce qui manque encore

- L'annulation ne couvre que la sculpture. Les paramètres, eux, régénèrent directement.
- Palette de livrée limitée à huit pastilles par canal, sans sélecteur libre.
- Le rendu de référence reste celui de WPF, à fonction fixe. Un rendu de qualité supérieure
  demanderait HelixToolkit.SharpDX, un rendu dans Unity, ou un rendu hors ligne — arbitrage non
  tranché.
