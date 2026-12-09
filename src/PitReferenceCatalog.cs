using System;
using System.Linq;

namespace EnduranceManager.SimHub
{
    // User-supplied inventory, not authoritative LMU identifiers or calibrated geometry.
    // These IDs never depend on displayed names or measured track lengths.
    public static class PitReferenceCatalog
    {
        public sealed class Reference
        {
            public string id, circuit, layout, pack;
            public Reference(string id,string circuit,string layout,string pack)
            { this.id=id;this.circuit=circuit;this.layout=layout;this.pack=pack; }
        }
        public static readonly Reference[] All = {
            new Reference("bahrain.gp","Bahreïn","Grand Prix","Jeu de base"),
            new Reference("bahrain.endurance","Bahreïn","Endurance","Jeu de base"),
            new Reference("bahrain.outer","Bahreïn","Outer","Jeu de base"),
            new Reference("bahrain.paddock","Bahreïn","Paddock","Jeu de base"),
            new Reference("fuji.gp","Fuji","Grand Prix","Jeu de base"),
            new Reference("fuji.classic","Fuji","Classic sans chicane","Jeu de base"),
            new Reference("lemans.24h","Le Mans — Circuit de la Sarthe","24 Heures","Jeu de base"),
            new Reference("lemans.mulsanne","Le Mans — Circuit de la Sarthe","Mulsanne sans chicanes","Jeu de base"),
            new Reference("monza.gp","Monza","Grand Prix","Jeu de base"),
            new Reference("monza.curva-grande","Monza","Curva Grande","Jeu de base"),
            new Reference("portimao.wec","Portimão — Algarve","Grand Prix / WEC","Jeu de base"),
            new Reference("portimao.elms","Portimão — Algarve","ELMS","Jeu de base"),
            new Reference("sebring.full","Sebring","Circuit complet","Jeu de base"),
            new Reference("sebring.school","Sebring","School","Jeu de base"),
            new Reference("spa.wec","Spa-Francorchamps","Grand Prix / WEC","Jeu de base"),
            new Reference("spa.endurance","Spa-Francorchamps","Endurance — stands spécifiques","Jeu de base"),
            new Reference("spa.elms","Spa-Francorchamps","ELMS","Jeu de base"),
            new Reference("imola.wec","Imola","Grand Prix / WEC","2024 Pack 1"),
            new Reference("imola.elms","Imola","ELMS","2024 Pack 1"),
            new Reference("cota.gp","Austin — COTA","Grand Prix","2024 Pack 2"),
            new Reference("cota.national","Austin — COTA","National","2024 Pack 2"),
            new Reference("interlagos.gp","Interlagos","Grand Prix","2024 Pack 3"),
            new Reference("lusail.gp","Lusail — Qatar","Grand Prix","2024 Pack 5"),
            new Reference("lusail.short","Lusail — Qatar","Short","2024 Pack 5"),
            new Reference("silverstone.elms","Silverstone","Grand Prix ELMS","ELMS Pack 1"),
            new Reference("silverstone.wec","Silverstone","Grand Prix WEC — Wing","ELMS Pack 1"),
            new Reference("silverstone.national","Silverstone","National","ELMS Pack 1"),
            new Reference("silverstone.international","Silverstone","International","ELMS Pack 1"),
            new Reference("paul-ricard.elms","Paul Ricard","ELMS principal","ELMS Pack 2"),
            new Reference("paul-ricard.1a","Paul Ricard","1A","ELMS Pack 2"),
            new Reference("paul-ricard.1a-v2","Paul Ricard","1A-V2","ELMS Pack 2"),
            new Reference("paul-ricard.1a-v2-short","Paul Ricard","1A-V2 Short","ELMS Pack 2"),
            new Reference("paul-ricard.3a","Paul Ricard","3A","ELMS Pack 2"),
            new Reference("barcelona.gp","Barcelone-Catalogne","Grand Prix sans chicane finale","ELMS Pack 3"),
            new Reference("daytona.road","Daytona","Circuit routier d’endurance","US Track Pack 1"),
            new Reference("laguna-seca.full","Laguna Seca","Circuit complet","US Track Pack 1"),
            new Reference("road-atlanta.full","Road Atlanta","Circuit complet","US Track Pack 2"),
            new Reference("long-beach.street","Long Beach","Circuit urbain","US Track Pack 2")
        };
        public static bool Contains(string id) => All.Any(x=>x.id==id);
        public static bool CanAssociate(string key,string id,Func<string,bool> known) =>
            !string.IsNullOrWhiteSpace(key) && key.Length<=512 && known(key) &&
            (string.IsNullOrEmpty(id) || Contains(id));
    }
}
