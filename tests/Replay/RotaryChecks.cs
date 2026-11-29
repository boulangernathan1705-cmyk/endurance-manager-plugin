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
            Is(m.View(1, now).Position == 2, "entrées ambiguës (entre deux contacts) : dernière position gardée");
            m.Observe(1, true, new[] {13}, now);
            Is(m.View(1, now).Position == 2, "position hors plage ignorée");
            m.Observe(1, true, new[] {1}, now);
            m.Observe(1, false, new[] {1}, now);
            Is(!m.View(1, now).Known && m.View(1, now).WidgetId == null, "déconnexion efface le réglage actif");
            m.Observe(1, true, new[] {2}, now);
            Is(m.View(1, now).Label == "Volume radio", "reconnexion");
            m.Observe(1, true, new int[0], now);
            Is(m.View(1, now).Label == "Volume radio", "aucune entrée active (impulsion terminée) : dernière position gardée");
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
            Is(inputs.View(1, now).Label == "Radio", "propriété manquante d'une autre position : la position active compte");
            inputs.Tick(p => true, now, stamp + 3 * step);
            Is(inputs.View(1, now).Label == "Radio", "deux entrées actives : dernière position gardée");
            inputs.Tick(p => 2, now, stamp + 4 * step);
            Is(inputs.View(1, now).Label == "Radio", "valeur non booléenne : rien d'inventé");
            try { inputs.Configure(new[] {cfg,cfg}); Is(false, "doublon refusé"); } catch (ArgumentException) { }
            inputs.Tick(read, now, stamp + 5 * step);
            Is(inputs.View(1, now).Label == "TC" && inputs.View(2, now) == null, "config invalide ne change rien");
            Is(inputs.View(1, now.AddSeconds(1)).Known, "une seconde sans appel de SimHub : position gardée (plus d'expiration à 500 ms)");
            Is(!inputs.View(1, now.AddSeconds(6)).Known, "SimHub ne rappelle plus le plugin depuis 5 s : position inconnue");
            inputs.Configure(null);
            int previousReads = reads;
            inputs.Tick(read, now, stamp + 6 * step);
            Is(reads == previousReads && inputs.View(1, now) == null, "désactivation");
            // V4.8 : rotary à impulsions, à contact permanent, 12 positions, déconnexion, position inconnue au démarrage.
            {
                var pulse = new RotaryInputs();
                var twelve = Enumerable.Range(1, 12).Select(i => new RotaryPositionConfig { Label = "F" + i, Input = RotaryInputs.Prefix + "Wheel_B" + i.ToString("00") }).ToArray();
                pulse.Configure(new[] { new RotaryConfig { Name = "Multi", Positions = twelve } });
                var t0 = DateTimeOffset.UtcNow; long s0 = System.Diagnostics.Stopwatch.GetTimestamp(); int k = 0;
                void At(double sec, Func<string, object> r) => pulse.Tick(r, t0.AddSeconds(sec), s0 + (++k) * step);
                Func<string, object> idle = p => false, none = p => null;
                Func<string, object> on(int pos) => p => p.EndsWith("_B" + pos.ToString("00"));
                At(0, idle);
                Is(!pulse.View(1, t0).Known, "démarrage : aucune position inventée");
                At(.1, on(7)); At(.15, idle); At(.6, idle); At(30, idle);
                var v = pulse.View(1, t0.AddSeconds(30));
                Is(v.Position == 7 && v.Label == "F7", "impulsion : position 7 gardée 30 s après le relâchement");
                At(31, on(12)); At(31.05, idle);
                Is(pulse.View(1, t0.AddSeconds(31.05)).Position == 12, "12 positions : la 12e");
                At(32, p => p.EndsWith("_B11") || p.EndsWith("_B12"));
                Is(pulse.View(1, t0.AddSeconds(32)).Position == 12, "contact permanent entre deux positions : pas de saut");
                At(32.1, on(11));
                Is(pulse.View(1, t0.AddSeconds(32.1)).Position == 11, "contact permanent : nouvelle position");
                At(40, none); At(40.5, none);
                Is(pulse.View(1, t0.AddSeconds(40.5)).Position == 11, "propriétés absentes moins d'une seconde : position gardée");
                At(41.2, none);
                Is(!pulse.View(1, t0.AddSeconds(41.2)).Known, "volant déconnecté (propriétés disparues) : position inconnue");
                At(42, idle);
                Is(!pulse.View(1, t0.AddSeconds(42)).Known, "reconnexion : rien d'inventé avant un vrai contact");
                At(42.1, on(3));
                Is(pulse.View(1, t0.AddSeconds(42.1)).Position == 3, "reconnexion : position réelle");
                // SimHub that only exposes a property once pressed (null while idle, never false): null = not pressed.
                var lazy = new RotaryInputs();
                lazy.Configure(new[] { new RotaryConfig { Name = "R", Positions = twelve.Take(4).ToArray() } });
                lazy.Tick(none, t0, s0 + 100 * step);
                Is(!lazy.View(1, t0).Known, "propriétés jamais vues : inconnu");
                lazy.Tick(p => p.EndsWith("_B02") ? (object)true : null, t0.AddSeconds(1), s0 + 101 * step);
                lazy.Tick(none, t0.AddSeconds(5), s0 + 102 * step);
                Is(lazy.View(1, t0.AddSeconds(5)).Position == 2, "propriétés nulles au repos : impulsion gardée");
                // Partially learnt rotary: unmapped positions no longer make it unknown.
                var part = new RotaryInputs();
                var some = twelve.Select((p, i) => i < 6 ? p : new RotaryPositionConfig { Label = p.Label, Input = "" }).ToArray();
                part.Configure(new[] { new RotaryConfig { Name = "P", Positions = some } });
                part.Tick(on(5), t0, s0 + 200 * step);
                Is(part.View(1, t0).Position == 5, "rotary appris en partie : les positions apprises marchent");
                // Temporary window: only after a change, for its duration.
                var tmp = new RotaryManager();
                tmp.Configure(1, new RotaryDefinition("T", new[] {"A","B"}, mode: RotaryDisplayMode.Temporary, seconds: 2));
                tmp.Observe(1, true, new[] {1}, t0);
                tmp.Observe(1, true, new int[0], t0.AddSeconds(.2));
                Is(tmp.View(1, t0.AddSeconds(1)).WindowVisible && !tmp.View(1, t0.AddSeconds(3)).WindowVisible && tmp.View(1, t0.AddSeconds(3)).Known,
                    "fenêtre temporaire : 2 s après le changement, puis cachée ; la position reste connue pour le dash");
            }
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
