# Nomenclature SimHub — tranche télémétrie (01/12/2026)

Le préfixe public est EnduranceManagerPlugin.Telemetrie. Les anciennes propriétés ne sont ni retirées ni modifiées. Les alias réutilisent exactement le même délégué, sans nouvelle lecture LMU ou dépendance tierce. Les propriétés historiques à vocation d'affichage (Mur, Course, BlackBox, Essais, Profils, StreamDeck hors liste) restent à auditer et à migrer séparément. Pas de changement du contrat site.

## Correspondance exhaustive des propriétés de Telemetry.cs avant enrichissement

| Ancien nom | Nom canonique |
|---|---|
| Voiture.Reglages.TC | Telemetrie.Electronique.TractionControl.NiveauTexte |
| Voiture.Reglages.CoupureTC | Telemetrie.Electronique.TractionControl.CoupureTexte |
| Voiture.Reglages.GlisseTC | Telemetrie.Electronique.TractionControl.GlissementTexte |
| Voiture.Reglages.ABS | Telemetrie.Electronique.ABS.NiveauTexte |
| Voiture.Reglages.Carto | Telemetrie.Electronique.Cartographie.Texte |
| Voiture.Reglages.Migration | Telemetrie.Electronique.MigrationFreinage.Texte |
| Voiture.Reglages.AntiroulisAV | Telemetrie.Electronique.Antiroulis.AvantTexte |
| Voiture.Reglages.AntiroulisAR | Telemetrie.Electronique.Antiroulis.ArriereTexte |
| Voiture.Reglages.Repartition | Telemetrie.Electronique.RepartitionFreinage.AvantTexte |
| Voiture.Reglages.Regen | Telemetrie.Electronique.Hybride.RechargeTexte |
| Voiture.ABSActif | Telemetrie.Electronique.ABS.Intervention |
| Voiture.TCActif | Telemetrie.Electronique.TractionControl.Intervention |
| Voiture.LimiteurStands | Telemetrie.Stands.LimiteurActif |
| Voiture.Limiteur | Telemetrie.Voiture.LimiteurVitesseActif |
| Voiture.EssuieGlaces | Telemetrie.Voiture.EssuieGlaces.Niveau |
| Voiture.Phares | Telemetrie.Voiture.Phares.EtatBrut |
| Voiture.LiftAndCoast | Telemetrie.Electronique.LiftAndCoast.ProgressionBrute |
| Voiture.Turbo_kPa | Telemetrie.Moteur.PressionTurbo_kPa |
| Voiture.Hybride.Etat | Telemetrie.Energie.Hybride.EtatBrut |
| Voiture.Hybride.Charge_% | Telemetrie.Energie.Batterie.Charge_Pct |
| Voiture.Hybride.Source | Telemetrie.Energie.Batterie.Source |
| Voiture.Hybride.Moteur_C | Telemetrie.Energie.Hybride.TemperatureMoteur_C |
| Voiture.Hybride.Eau_C | Telemetrie.Energie.Hybride.TemperatureEau_C |
| Voiture.Hybride.Regime | Telemetrie.Energie.Hybride.Regime_tr_min |
| Voiture.Hybride.Couple_Nm | Telemetrie.Energie.Hybride.Couple_Nm |
| Voiture.Ecart.Devant | Telemetrie.Classement.Ecart.Devant_s |
| Voiture.Ecart.Derriere | Telemetrie.Classement.Ecart.Derriere_s |
| Voiture.DeltaMeilleur | Telemetrie.Chronometrage.DeltaMeilleur_s |
| Voiture.TourInvalide | Telemetrie.Chronometrage.TourInvalide |
| Voiture.TourCompte | Telemetrie.Chronometrage.TourCompte.EtatBrut |
| Voiture.Drapeau | Telemetrie.Drapeaux.Pilote.CodeBrut |
| Voiture.SousJaune | Telemetrie.Drapeaux.Pilote.SousJaune |
| Voiture.EtatStands | Telemetrie.Stands.EtatBrut |
| StreamDeck.PitRequested | Telemetrie.Commandes.Stands.DemandeActive |
| StreamDeck.PitRequestText | Telemetrie.Commandes.Stands.DemandeTexte |
| StreamDeck.HeadlightsText | Telemetrie.Commandes.Phares.Texte |
| StreamDeck.RegenAvailable | Telemetrie.Commandes.Hybride.RechargeDisponible |
| StreamDeck.Driver | Telemetrie.Voiture.Pilote |
| Voiture.DernierChoc.Temps | Telemetrie.Degats.DernierChoc.TempsSeance_s |
| Voiture.DernierChoc.Force | Telemetrie.Degats.DernierChoc.IntensiteBrute |
| Voiture.LimitesPiste.Pas | Telemetrie.Penalites.LimitesPiste.Pas |
| Seance.LimitesPiste.PasParPenalite | Telemetrie.Penalites.LimitesPiste.PasParPenalite |
| Seance.LimitesPiste.PasParPoint | Telemetrie.Penalites.LimitesPiste.PasParPoint |
| Seance.DrapeauSecteur1 | Telemetrie.Drapeaux.Secteur1.CodeBrut |
| Seance.DrapeauSecteur2 | Telemetrie.Drapeaux.Secteur2.CodeBrut |
| Seance.DrapeauSecteur3 | Telemetrie.Drapeaux.Secteur3.CodeBrut |
| Seance.FeuxDepart | Telemetrie.Seance.FeuxDepart.CodeBrut |
| Seance.Adherence | Telemetrie.Piste.Adherence.NiveauBrut |
| Seance.Nuages | Telemetrie.Meteo.Nuages.NiveauBrut |
| Seance.Heure_s | Telemetrie.Seance.HeureJeu_s |
| Seance.HumiditeMoyenne | Telemetrie.Piste.HumiditeMoyenne_Pct |
| Seance.Vent_ms | Telemetrie.Meteo.Vent_m_s |
| Seance.TempsRestant | Telemetrie.Seance.TempsRestant_s |
| Voiture.Pneus.AVG.Bande.Interieur | Telemetrie.Pneus.AVG.TemperatureBande.Interieur_C |
| Voiture.Pneus.AVG.Bande.Milieu | Telemetrie.Pneus.AVG.TemperatureBande.Milieu_C |
| Voiture.Pneus.AVG.Bande.Exterieur | Telemetrie.Pneus.AVG.TemperatureBande.Exterieur_C |
| Voiture.Pneus.AVG.Couche.Interieur | Telemetrie.Pneus.AVG.TemperatureCouche.Interieur_C |
| Voiture.Pneus.AVG.Couche.Milieu | Telemetrie.Pneus.AVG.TemperatureCouche.Milieu_C |
| Voiture.Pneus.AVG.Couche.Exterieur | Telemetrie.Pneus.AVG.TemperatureCouche.Exterieur_C |
| Voiture.Pneus.AVG.Carcasse | Telemetrie.Pneus.AVG.TemperatureCarcasse_C |
| Voiture.Pneus.AVG.Ideale | Telemetrie.Pneus.AVG.TemperatureIdeale_C |
| Voiture.Pneus.AVG.Restant_% | Telemetrie.Pneus.AVG.GommeRestante_Pct |
| Voiture.Pneus.AVG.Pression_kPa | Telemetrie.Pneus.AVG.Pression_kPa |
| Voiture.Pneus.AVG.Frein | Telemetrie.Freins.AVG.Temperature_C |
| Voiture.Pneus.AVG.Gomme | Telemetrie.Pneus.AVG.Gomme.Code |
| Voiture.Pneus.AVG.Crevaison | Telemetrie.Pneus.AVG.Crevaison |
| Voiture.Pneus.AVG.Perdue | Telemetrie.Pneus.AVG.RouePerdue |
| Voiture.Pneus.AVG.Carrossage | Telemetrie.Suspensions.AVG.Carrossage_deg |
| Voiture.Pneus.AVG.Charge_N | Telemetrie.Pneus.AVG.Charge_N |
| Voiture.Pneus.AVG.Adherence | Telemetrie.Pneus.AVG.Adherence_Fraction |
| Voiture.Pneus.AVG.Suspension_mm | Telemetrie.Suspensions.AVG.Compression_mm |
| Voiture.Pneus.AVG.Hauteur_mm | Telemetrie.Suspensions.AVG.HauteurCaisse_mm |
| Voiture.Pneus.AVD.Bande.Interieur | Telemetrie.Pneus.AVD.TemperatureBande.Interieur_C |
| Voiture.Pneus.AVD.Bande.Milieu | Telemetrie.Pneus.AVD.TemperatureBande.Milieu_C |
| Voiture.Pneus.AVD.Bande.Exterieur | Telemetrie.Pneus.AVD.TemperatureBande.Exterieur_C |
| Voiture.Pneus.AVD.Couche.Interieur | Telemetrie.Pneus.AVD.TemperatureCouche.Interieur_C |
| Voiture.Pneus.AVD.Couche.Milieu | Telemetrie.Pneus.AVD.TemperatureCouche.Milieu_C |
| Voiture.Pneus.AVD.Couche.Exterieur | Telemetrie.Pneus.AVD.TemperatureCouche.Exterieur_C |
| Voiture.Pneus.AVD.Carcasse | Telemetrie.Pneus.AVD.TemperatureCarcasse_C |
| Voiture.Pneus.AVD.Ideale | Telemetrie.Pneus.AVD.TemperatureIdeale_C |
| Voiture.Pneus.AVD.Restant_% | Telemetrie.Pneus.AVD.GommeRestante_Pct |
| Voiture.Pneus.AVD.Pression_kPa | Telemetrie.Pneus.AVD.Pression_kPa |
| Voiture.Pneus.AVD.Frein | Telemetrie.Freins.AVD.Temperature_C |
| Voiture.Pneus.AVD.Gomme | Telemetrie.Pneus.AVD.Gomme.Code |
| Voiture.Pneus.AVD.Crevaison | Telemetrie.Pneus.AVD.Crevaison |
| Voiture.Pneus.AVD.Perdue | Telemetrie.Pneus.AVD.RouePerdue |
| Voiture.Pneus.AVD.Carrossage | Telemetrie.Suspensions.AVD.Carrossage_deg |
| Voiture.Pneus.AVD.Charge_N | Telemetrie.Pneus.AVD.Charge_N |
| Voiture.Pneus.AVD.Adherence | Telemetrie.Pneus.AVD.Adherence_Fraction |
| Voiture.Pneus.AVD.Suspension_mm | Telemetrie.Suspensions.AVD.Compression_mm |
| Voiture.Pneus.AVD.Hauteur_mm | Telemetrie.Suspensions.AVD.HauteurCaisse_mm |
| Voiture.Pneus.ARG.Bande.Interieur | Telemetrie.Pneus.ARG.TemperatureBande.Interieur_C |
| Voiture.Pneus.ARG.Bande.Milieu | Telemetrie.Pneus.ARG.TemperatureBande.Milieu_C |
| Voiture.Pneus.ARG.Bande.Exterieur | Telemetrie.Pneus.ARG.TemperatureBande.Exterieur_C |
| Voiture.Pneus.ARG.Couche.Interieur | Telemetrie.Pneus.ARG.TemperatureCouche.Interieur_C |
| Voiture.Pneus.ARG.Couche.Milieu | Telemetrie.Pneus.ARG.TemperatureCouche.Milieu_C |
| Voiture.Pneus.ARG.Couche.Exterieur | Telemetrie.Pneus.ARG.TemperatureCouche.Exterieur_C |
| Voiture.Pneus.ARG.Carcasse | Telemetrie.Pneus.ARG.TemperatureCarcasse_C |
| Voiture.Pneus.ARG.Ideale | Telemetrie.Pneus.ARG.TemperatureIdeale_C |
| Voiture.Pneus.ARG.Restant_% | Telemetrie.Pneus.ARG.GommeRestante_Pct |
| Voiture.Pneus.ARG.Pression_kPa | Telemetrie.Pneus.ARG.Pression_kPa |
| Voiture.Pneus.ARG.Frein | Telemetrie.Freins.ARG.Temperature_C |
| Voiture.Pneus.ARG.Gomme | Telemetrie.Pneus.ARG.Gomme.Code |
| Voiture.Pneus.ARG.Crevaison | Telemetrie.Pneus.ARG.Crevaison |
| Voiture.Pneus.ARG.Perdue | Telemetrie.Pneus.ARG.RouePerdue |
| Voiture.Pneus.ARG.Carrossage | Telemetrie.Suspensions.ARG.Carrossage_deg |
| Voiture.Pneus.ARG.Charge_N | Telemetrie.Pneus.ARG.Charge_N |
| Voiture.Pneus.ARG.Adherence | Telemetrie.Pneus.ARG.Adherence_Fraction |
| Voiture.Pneus.ARG.Suspension_mm | Telemetrie.Suspensions.ARG.Compression_mm |
| Voiture.Pneus.ARG.Hauteur_mm | Telemetrie.Suspensions.ARG.HauteurCaisse_mm |
| Voiture.Pneus.ARD.Bande.Interieur | Telemetrie.Pneus.ARD.TemperatureBande.Interieur_C |
| Voiture.Pneus.ARD.Bande.Milieu | Telemetrie.Pneus.ARD.TemperatureBande.Milieu_C |
| Voiture.Pneus.ARD.Bande.Exterieur | Telemetrie.Pneus.ARD.TemperatureBande.Exterieur_C |
| Voiture.Pneus.ARD.Couche.Interieur | Telemetrie.Pneus.ARD.TemperatureCouche.Interieur_C |
| Voiture.Pneus.ARD.Couche.Milieu | Telemetrie.Pneus.ARD.TemperatureCouche.Milieu_C |
| Voiture.Pneus.ARD.Couche.Exterieur | Telemetrie.Pneus.ARD.TemperatureCouche.Exterieur_C |
| Voiture.Pneus.ARD.Carcasse | Telemetrie.Pneus.ARD.TemperatureCarcasse_C |
| Voiture.Pneus.ARD.Ideale | Telemetrie.Pneus.ARD.TemperatureIdeale_C |
| Voiture.Pneus.ARD.Restant_% | Telemetrie.Pneus.ARD.GommeRestante_Pct |
| Voiture.Pneus.ARD.Pression_kPa | Telemetrie.Pneus.ARD.Pression_kPa |
| Voiture.Pneus.ARD.Frein | Telemetrie.Freins.ARD.Temperature_C |
| Voiture.Pneus.ARD.Gomme | Telemetrie.Pneus.ARD.Gomme.Code |
| Voiture.Pneus.ARD.Crevaison | Telemetrie.Pneus.ARD.Crevaison |
| Voiture.Pneus.ARD.Perdue | Telemetrie.Pneus.ARD.RouePerdue |
| Voiture.Pneus.ARD.Carrossage | Telemetrie.Suspensions.ARD.Carrossage_deg |
| Voiture.Pneus.ARD.Charge_N | Telemetrie.Pneus.ARD.Charge_N |
| Voiture.Pneus.ARD.Adherence | Telemetrie.Pneus.ARD.Adherence_Fraction |
| Voiture.Pneus.ARD.Suspension_mm | Telemetrie.Suspensions.ARD.Compression_mm |
| Voiture.Pneus.ARD.Hauteur_mm | Telemetrie.Suspensions.ARD.HauteurCaisse_mm |

## Enrichissement

- Dégâts carrosserie : huit zones 0..7, ordre avant puis côté gauche, arrière, côté droit, issu du commentaire de Sample.Dents et de la vérification en jeu rapportée dans #43. Niveau brut 0–2 ; valeur absente/hors plage = null. Pas de pourcentage de dégâts inventé.
- Glissement longitudinal : fraction signée calculée existante Wheel.Slip ; zéro à basse vitesse selon la méthode actuelle, pas une mesure de glissement lateral.
- Freins : pression de commande fraction brute, différente de l'usure/état mécanique. Températures Celsius ; écart température bande = intérieur moins extérieur.
- Électronique : niveaux numériques distincts des textes d'affichage ; zéro valide lorsque max connu ; sinon null.
- Identité véhicule, position tour, commandes, carburant, températures moteur, état stands, piste et séance : champs Sample existants.
- La présence dans un export SimHub (Lovely, NeoRed, ATSRHub, DNR) ne suffit pas à valider une unité ni la fraîcheur. Dégâts aérodynamiques/suspensions, condition des freins, changements de réglage, bilan de tour et perte aux stands restent à auditer en priorité ; ne pas assimiler suspension compression à dégâts ni pression de frein à état.
- Codes bruts des drapeaux et de séance conservés, sans inventer leur sens. Le jaune localisé et la préalerte 200 m restent un chantier séparé.
- Les alias préservent les conventions de disponibilité historiques ; la normalisation complète des sentinelles est un autre chantier nécessitant des tests réels.

Tests prévus : noms uniques, alias même délégué, correspondance des huit zones, absence/valeur zéro, réglage numérique et glissement. CI et essai réel à vérifier.
