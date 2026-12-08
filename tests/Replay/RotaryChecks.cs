using System;
using System.Linq;

namespace EnduranceManager.SimHub.Replay
{
    public static class RotaryChecks
    {
        public static bool Run()
        {
            int errors = 0;
            void Is(bool ok, string what) { if (!ok) { errors++; Console.WriteLine("ÉCHEC Rotary : " + what); } }
            var m = new RotaryManager();
            var now = DateTimeOffset.UtcNow;
            var names = Enumerable.Range(1, 12).Select(i => "Fonction " + i).ToArray();
            names[0] = "Traction control";
            names[1] = "Volume radio";
            var widgets = new string[12];
            widgets[0] = "electronics.tc";
            Is(m.View(1, now) == null, "aucun rotary par défaut");
            m.Configure(1, new RotaryDefinition("Principal", names, widgets));
            m.Configure(2, new RotaryDefinition("Secondaire", new[] {"Essuie-glaces", "Phares"}, mode: RotaryDisplayMode.Temporary));
            m.Configure(3, new RotaryDefinition("Troisième", new[] {"A", "B"}, mode: RotaryDisplayMode.DashOnly));
            m.Configure(4, new RotaryDefinition("Quatrième", names));
            names[0] = "mutation";
            widgets[0] = "mutation";
            Is(!m.View(1, now).Known && !m.View(1, now).WindowVisible, "position inconnue au démarrage");
            m.Observe(1, true, new[] {1}, now);
            Is(m.View(1, now).Label == "Traction control" && m.View(1, now).WidgetId == "electronics.tc", "nom et widget explicite");
            m.Observe(1, true, new[] {2}, now);
            Is(m.View(1, now).Label == "Volume radio" && m.View(1, now).WidgetId == null, "nom libre sans widget");
            m.Observe(2, true, new[] {2}, now);
            m.Observe(3, true, new[] {1}, now);
            m.Observe(4, true, new[] {12}, now);
            Is(m.View(1, now).Position == 2 && m.View(2, now).Position == 2 && m.View(4, now).Position == 12, "quatre sélecteurs indépendants");
            Is(m.View(2, now).WindowVisible && !m.View(3, now).WindowVisible && m.View(3, now).Known, "modes d'affichage");
            m.Observe(2, true, new[] {2}, now.AddSeconds(1));
            Is(!m.View(2, now.AddSeconds(2)).WindowVisible && m.View(2, now.AddSeconds(2)).Known, "notification identique ne relance pas le popup");
            m.Observe(2, true, new[] {1}, now.AddSeconds(3));
            Is(m.View(2, now.AddSeconds(3)).WindowVisible, "changement réaffiche le popup");
            m.Observe(1, true, new[] {1,2}, now);
            Is(!m.View(1, now).Known, "entrées ambiguës");
            m.Observe(1, true, new[] {13}, now);
            Is(!m.View(1, now).Known, "position hors plage");
            m.Observe(1, true, new[] {1}, now);
            m.Observe(1, false, new[] {1}, now);
            Is(!m.View(1, now).Known && m.View(1, now).WidgetId == null, "déconnexion efface le réglage actif");
            m.Observe(1, true, new[] {2}, now);
            Is(m.View(1, now).Label == "Volume radio", "reconnexion");
            m.Observe(1, true, new int[0], now.AddMilliseconds(100));
            Is(m.View(1, now.AddSeconds(3)).Position == 2 && m.View(1, now.AddSeconds(3)).WindowVisible, "impulsion relâchée : position permanente conservée");
            m.Observe(1, true, new[] {1,2}, now.AddSeconds(4));
            m.Observe(1, true, new int[0], now.AddSeconds(4));
            Is(!m.View(1, now.AddSeconds(4)).Known, "ambiguïté suivie d'un relâchement : pas de position devinée");
            m.Observe(1, true, new[] {12}, now.AddSeconds(5));
            m.Observe(1, true, new int[0], now.AddSeconds(5));
            Is(m.View(1, now.AddSeconds(5)).Position == 12, "nouvelle impulsion confirmée");
            m.Observe(2, true, new[] {2}, now.AddSeconds(10));
            m.Observe(2, true, new int[0], now.AddSeconds(11));
            Is(!m.View(2, now.AddSeconds(12)).WindowVisible && m.View(2, now.AddSeconds(12)).Position == 2, "relâchement ne relance pas le popup temporaire");
            m.Observe(3, true, new int[0], now.AddSeconds(12));
            Is(m.View(3, now.AddSeconds(12)).Position == 1 && !m.View(3, now.AddSeconds(12)).WindowVisible, "dash seul conserve la position");
            Is(m.View(4, now.AddSeconds(12)).Position == 12, "autres rotaries non affectés");
            m.Observe(1, false, new int[0], now.AddSeconds(13));
            m.Observe(1, true, new int[0], now.AddSeconds(14));
            Is(!m.View(1, now.AddSeconds(14)).Known, "reconnexion sans impulsion : position inconnue");
            m.Configure(1, new RotaryDefinition("Autre", new[] {"X","Y"}));
            Is(!m.View(1, now).Known, "reconfiguration invalide la position");
            m.Configure(4, null);
            Is(m.View(4, now) == null, "désactivation individuelle");
            try { m.Configure(5, null); Is(false, "cinquième refusé"); } catch (ArgumentOutOfRangeException) { }
            // Adapter: no reads when disabled, complete snapshot needed, invalid config preserves old mapping.
            var inputs = new RotaryInputs();
            int reads = 0;
            Func<string, object> read = p => { reads++; return p.EndsWith("B01") ? (object)true : 0; };
            long stamp = System.Diagnostics.Stopwatch.GetTimestamp();
            long step = System.Diagnostics.Stopwatch.Frequency;
            inputs.Tick(read, now, stamp);
            Is(reads == 0, "aucune lecture désactivé");
            var cfg = new RotaryConfig { Name = "Test", Positions = new[] {
                new RotaryPositionConfig { Label = "TC", Input = RotaryInputs.Prefix + "GT_Neo_B01", Widget = "electronics.tc" },
                new RotaryPositionConfig { Label = "Radio", Input = RotaryInputs.Prefix + "GT_Neo_B02" } } };
            inputs.Configure(new[] {cfg});
            inputs.Tick(read, now, stamp);
            Is(reads == 2 && inputs.View(1, now).Label == "TC", "instantané initial");
            inputs.Tick(read, now, stamp);
            Is(reads == 2, "cadence bornée");
            inputs.Tick(p => p.EndsWith("B02") ? (object)"1" : false, now, stamp + step);
            Is(inputs.View(1, now).Label == "Radio", "position réelle suivante");
            inputs.Tick(p => p.EndsWith("B02") ? (object)true : null, now, stamp + 2 * step);
            Is(!inputs.View(1, now).Known, "propriété manquante");
            inputs.Tick(p => true, now, stamp + 3 * step);
            Is(!inputs.View(1, now).Known, "deux entrées actives");
            inputs.Tick(p => 2, now, stamp + 4 * step);
            Is(!inputs.View(1, now).Known, "valeur non booléenne");
            try { inputs.Configure(new[] {cfg,cfg}); Is(false, "doublon refusé"); } catch (ArgumentException) { }
            inputs.Tick(read, now, stamp + 5 * step);
            Is(inputs.View(1, now).Label == "TC" && inputs.View(2, now) == null, "config invalide ne change rien");
            Is(!inputs.View(1, now.AddSeconds(1)).Known, "échantillon expiré lorsque SimHub ne rappelle plus le plugin");
            // Black Box selection is independent of window mode and has no stale state.
            cfg.ShowInBlackBox = true;
            cfg.Mode = RotaryDisplayMode.DashOnly;
            inputs.Configure(new[] {cfg});
            Is(inputs.BlackBoxCount == 1 && inputs.BlackBoxLabel(0, now) == "—", "bandeau sélectionné, position inconnue");
            inputs.Tick(read, now, stamp + 6 * step);
            Is(inputs.BlackBoxLabel(0, now) == "TC" && inputs.BlackBoxView(0, now).RecentlyChanged && !inputs.BlackBoxView(0, now).WindowVisible, "bandeau indépendant du mode fenêtre");
            for (int j = 1; j <= 20; j++) inputs.Tick(p => false, now.AddMilliseconds(j * 100), stamp + 6 * step + j * step / 10);
            Is(inputs.BlackBoxLabel(0, now.AddSeconds(2)) == "TC" && !inputs.BlackBoxView(0, now.AddSeconds(2)).RecentlyChanged, "impulsion relâchée : nom permanent, surlignage expiré");
            Is(inputs.BlackBoxLabel(0, now.AddSeconds(3)) == "—", "bandeau stable si signal expiré");
            var selected = Enumerable.Range(0, 4).Select(i => new RotaryConfig {
                ShowInBlackBox = i == 1 || i == 3,
                Positions = new[] { new RotaryPositionConfig { Label = "Fonction longue " + i, Input = RotaryInputs.Prefix + "B" + i + "A" }, new RotaryPositionConfig { Label = "B", Input = RotaryInputs.Prefix + "B" + i + "B" } }
            }).ToArray();
            inputs.Configure(selected);
            inputs.Tick(p => p.EndsWith("A"), now, stamp + 9 * step);
            Is(inputs.BlackBoxCount == 2 && inputs.BlackBoxView(0, now).Label == "Fonction longue 1" && inputs.BlackBoxView(1, now).Label == "Fonction longue 3", "deux rotaries choisis dans leur ordre");
            Is(inputs.BlackBoxLabel(0, now) == "Fonctio…", "nom long compacté");
            inputs.Tick(p => false, now.AddMilliseconds(100), stamp + 10 * step);
            Is(Enumerable.Range(1, 4).All(i => inputs.View(i, now.AddMilliseconds(100)).Known), "quatre positions conservées après relâchement");
            inputs.Tick(p => false, now.AddSeconds(1), stamp + 11 * step);
            Is(Enumerable.Range(1, 4).All(i => !inputs.View(i, now.AddSeconds(1)).Known), "interruption sans consultation : quatre positions invalidées avant reprise");
            inputs.Tick(p => p.EndsWith("B"), now.AddSeconds(1.1), stamp + 12 * step);
            Is(Enumerable.Range(1, 4).All(i => inputs.View(i, now.AddSeconds(1.1)).Position == 2), "quatre nouvelles positions confirmées après reprise");
            selected[0].ShowInBlackBox = true;
            try { inputs.Configure(selected); Is(false, "troisième sélection refusée"); } catch (ArgumentException) { }
            Is(inputs.BlackBoxCount == 2, "sélection précédente conservée");
            inputs.Configure(null);
            Is(inputs.BlackBoxCount == 0 && inputs.BlackBoxLabel(0, now) == "", "bandeau absent sans rotary");
            int previousReads = reads;
            inputs.Tick(read, now, stamp + 6 * step);
            Is(reads == previousReads && inputs.View(1, now) == null, "désactivation");
            var capture = new JoystickCapture();
            capture.Press("JoystickPlugin.GT_Neo_B01", now);
            Is(!capture.Pending, "aucune capture hors apprentissage");
            capture.Start(now);
            capture.Press("ControlMapperPlugin.TC", now);
            capture.Tick(p => true, now);
            Is(capture.Pending, "ne capture pas les sorties du Control Mapper");
            capture.Press("JoystickPlugin.GT_Neo_B01", now);
            capture.Tick(p => false, now);
            Is(capture.Pending, "attend une propriété réellement maintenue");
            capture.Tick(p => true, now);
            var captured = Newtonsoft.Json.Linq.JObject.FromObject(capture.View(now));
            Is(!capture.Pending && (string)captured["property"] == JoystickInput.Prefix + "GT_Neo_B01", "capture confirmée par propriété");
            capture.Start(now);
            capture.Press("JoystickPlugin.GT_Neo_B02", now);
            capture.Tick(p => true, now.AddSeconds(16));
            Is(!capture.Pending && Newtonsoft.Json.Linq.JObject.FromObject(capture.View(now))["property"].Type == Newtonsoft.Json.Linq.JTokenType.Null, "capture expirée");
            capture.Start(now); capture.Cancel();
            Is(!capture.Pending, "annulation");
            Console.WriteLine(errors == 0 ? "OK    Rotary : quatre sélecteurs, noms, fenêtres et états inconnus" : "ÉCHEC Rotary : " + errors);
            return errors == 0;
        }
    }
}
