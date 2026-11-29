using System;
namespace EnduranceManager.SimHub.Replay
{
    public static class DisplayChecks
    {
        public static bool Run()
        {
            int failures=0;
            void Is(bool ok,string why) { if(!ok){failures++;Console.WriteLine("ÉCHEC écran : "+why);} }
            Is(WallServer.WheelPageAllowed(true,"127.0.0.1:8686","GET",WallServer.WheelPage),"passerelle locale");
            Is(!WallServer.WheelPageAllowed(false,"127.0.0.1:8686","GET",WallServer.WheelPage),"passerelle interdite réseau");
            Is(!WallServer.WheelPageAllowed(true,"localhost:8686","POST",WallServer.WheelPage),"passerelle lecture seule");
            Is(!WallServer.WheelPageAllowed(true,"evil.example:8686","GET",WallServer.WheelPage),"hôte non local interdit");
            Is(!WallServer.WheelPageAllowed(true,"localhost:8686","GET","action"),"aucune exception action");
            Is(!WallServer.WheelPageAllowed(true,"localhost:8686","GET","etat"),"aucune exception état");
            Is(WallServer.WheelFramePolicy.Contains("http://localhost:8888") && !WallServer.WheelFramePolicy.Contains("*"),"parents SimHub restreints");
            Is(!Dashes.WheelBridge("https://example.com/ecran/race-dash-wheel.html").HasValue,"URL distante refusée");
            var empty=DisplayPlan.Validate(null);
            Is(empty.Length==0,"aucune affectation par défaut");
            var wall=new DisplayAssignment {Tool="wall",Monitor="DISPLAY2",Auto=true};
            var r=new DisplayAssignment {Tool="rotary",Monitor="DISPLAY3",Corner="bottomLeft"};
            var valid=DisplayPlan.Validate(new[]{wall,r});
            wall.Monitor="";
            Is(valid[0].Monitor=="DISPLAY2"&&valid[0].Auto,"copie des réglages");
            Is(!DisplayPlan.Validate(new[]{wall})[0].Auto,"pas de lancement automatique sans écran");
            try { DisplayPlan.Validate(new[]{r,new DisplayAssignment{Tool="rotary1",Monitor="DISPLAY4"}}); Is(false,"groupe et individuel simultanés"); } catch(ArgumentException){}
            try { DisplayPlan.Validate(new[]{r,r}); Is(false,"affectation dupliquée"); } catch(ArgumentException){}
            try { DisplayPlan.Validate(new[]{new DisplayAssignment{Tool="arbitrary",Monitor="DISPLAY2"}}); Is(false,"outil non supporté"); } catch(ArgumentException){}
            var full=DisplayPlan.Place(-1920,-80,1920,1080,"topRight",true,1);
            Is(full.X==-1920&&full.Y==-80&&full.W==1920&&full.H==1080,"plein écran à gauche du principal");
            var small=DisplayPlan.Place(0,0,240,100,"bottomRight",false,4);
            Is(small.X>=0&&small.Y>=0&&small.X+small.W<=240&&small.Y+small.H<=100,"petit écran, aucun dépassement");
            var popup=DisplayPlan.Place(1920,0,1280,750,"topRight",false,1);
            Is(popup.X+popup.W==3188&&popup.Y==12,"position mémorisable");
            var free=DisplayPlan.Validate(new[]{new DisplayAssignment{Tool="rotary1",Monitor="DISPLAY2",Corner="free",X=50,Y=75,Scale=150}})[0];
            Is(free.X==50&&free.Y==75&&free.Scale==150,"position libre et taille conservées");
            var freeRect=DisplayPlan.Place(-1280,-750,1280,750,free.Corner,false,1,false,free.X,free.Y,free.Scale);
            Is(freeRect.X==-880&&freeRect.Y==-280&&freeRect.W==480&&freeRect.H==123,"placement relatif sur moniteur négatif");
            var edge=DisplayPlan.Place(0,0,240,100,"free",false,4,false,100,100,200);
            Is(edge.X==0&&edge.Y==0&&edge.W==240&&edge.H==100,"grande taille limitée aux dimensions de l’écran");
            try { DisplayPlan.Validate(new[]{new DisplayAssignment{Tool="rotary1",Monitor="DISPLAY2",Corner="free",X=101}}); Is(false,"position hors limites"); } catch(ArgumentException){}
            try { DisplayPlan.Validate(new[]{new DisplayAssignment{Tool="rotary1",Monitor="DISPLAY2",Scale=0}}); Is(false,"taille invalide"); } catch(ArgumentException){}
            Console.WriteLine(failures==0?"OK    Écrans : affectations, groupes, géométrie":"ÉCHEC Écrans : "+failures);
            return failures==0;
        }
    }
}
