# Stands DEV — collecte indépendante 10/10 (08/12/2026)

Le moteur spatial LMU est conservé. Cette révision rétablit une collecte locale indépendante du mur, toutes catégories confondues.
- 10 entrées et 10 sorties concordantes, sans quota par famille, par voiture ou par séance. IA, joueur et pilotes distants admis ; replay, garage et fin exclus.
- Chaque direction s'arrête séparément après 10 mesures à ±5 m de leur médiane, avec au moins 80 % de concordance. Les mesures discordantes restent visibles dans les données locales ; aucun nombre de passages ne valide une géométrie à lui seul.
- Les transitions mInPits doivent être encadrées par deux positions continues sur la voie, progressant dans le sens de circulation, à au plus 0,5 s d'intervalle. Une entrée exige la séparation observée avant la ligne ; une sortie exige la jonction observée après la ligne. Une répétition du même sens pour un même slot en moins de 15 s ne compte pas.
- La carte locale type 0/1 donne les bretelles ; le calage sur mLapDist et les positions projetées restent des candidats à éprouver, pas des frontières officielles du jeu.
- Les observations, le calage et le candidat sont sauvegardés par empreinte SHA-256 de la circulation V2 dans Documents/Endurance Manager/Stands-collecte-v3.json, indépendamment du nom LMU. Les anciens Stands-limiteur.json, captures gzip et catalogues ne sont ni supprimés ni assimilés à dix passages.
- Une fois 10/10 cohérents, l'apprentissage et le journal cessent ; la projection nécessaire à l'affichage reste active lorsque le mur est ouvert. Le catalogue publié a priorité et désactive la collecte. Le candidat local reste validated=false.
- DEV uniquement pour l'expérimentation ; pas d'upload, pas de publication automatique. La validation administrative, l'import des anciennes captures, le contrat de contribution serveur restent des chantiers séparés. Le catalogue commun existant est toujours téléchargé normalement.

L'onglet Collecte DEV montre les mesures concordantes, les deux compteurs, les candidats locaux et l'inventaire historique (non associé automatiquement). Le bouton dans Modules ou Collecte permet de désactiver l'acquisition.

## Vérification
Tests synthétiques : neuf passages insuffisants, dix concordants, rejet d'un écart, persistance à cinq passages, alias de nom, changement d'empreinte, sens de carte, garage et projection. Vérifier la CI Windows et le vrai LMU. Priorité : Road Atlanta, Spa WEC/Endurance, Imola, Long Beach, Le Mans. La tolérance de 5 m et le seuil 80 % sont provisoires. Ne pas publier en PUBLIC ou fusionner dans main avant validation.
## Validation locale DEV
Une configuration concordante expose un bouton pour ouvrir le mur sur l'empreinte actuelle, quatre confirmations de contrôle visuel, puis Valider localement (hors piste). Les observations et le candidat original sont conservés. Une validation est liée aux valeurs exactes revues et peut être exportée individuellement ou avec les autres validations ; le catalogue commun reste distinct. Refuser et recommencer exige LMU fermé et une confirmation : le candidat est archivé avant retrait, les autres configurations restent intactes. Aucune publication automatique ni modification du catalogue serveur ; le site utilise encore la publication statique via PR.
