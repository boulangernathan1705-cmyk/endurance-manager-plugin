using System;
using System.Collections.Generic;
using System.Linq;

namespace EnduranceManager.SimHub
{
    public sealed class DisplayAssignment
    {
        public string Tool { get; set; }
        public string Monitor { get; set; }
        public bool Auto { get; set; }
        public bool AutoTrack { get; set; }
        public string Corner { get; set; } = "topRight";
        // Relative to the available travel on the selected monitor, not the virtual desktop.
        public int X { get; set; } = 100;
        public int Y { get; set; }
        public int Scale { get; set; } = 100;
    }

    // Launch once per track entry; brief loss of data does not rearm.
    public sealed class TrackEntry
    {
        bool inside;
        DateTime? outsideSince;
        public bool Update(bool onTrack, DateTime now)
        {
            if (!onTrack) {
                if (!outsideSince.HasValue) outsideSince = now;
                if (now - outsideSince.Value >= TimeSpan.FromSeconds(2)) inside = false;
                return false;
            }
            outsideSince = null;
            if (inside) return false;
            inside = true; return true;
        }
        public void Reset() { inside = false; outsideSince = null; }
    }

    public static class DisplayPlan
    {
        public static readonly string[] Tools = { "wall", "dash", "rotary", "rotary1", "rotary2", "rotary3", "rotary4" };
        static readonly string[] Corners = { "topLeft", "topRight", "bottomLeft", "bottomRight", "free" };
        public static DisplayAssignment[] Validate(DisplayAssignment[] input)
        {
            input = input ?? new DisplayAssignment[0];
            if (input.Length > Tools.Length) throw new ArgumentException("Trop d'affichages.");
            var result = new List<DisplayAssignment>();
            foreach (var a in input)
            {
                if (a == null || !Tools.Contains(a.Tool) || result.Any(x => x.Tool == a.Tool))
                    throw new ArgumentException("Affichage invalide ou en double.");
                if (a.Monitor == null || a.Monitor.Length > 128 || a.Monitor.Any(char.IsControl))
                    throw new ArgumentException("Écran invalide.");
                if (!Corners.Contains(a.Corner)) throw new ArgumentException("Position invalide.");
                if (a.X < 0 || a.X > 100 || a.Y < 0 || a.Y > 100 || a.Scale < 50 || a.Scale > 200)
                    throw new ArgumentException("Placement ou taille invalide (X/Y 0–100, taille 50–200).");
                result.Add(new DisplayAssignment { Tool=a.Tool, Monitor=a.Monitor, Auto=a.Auto && a.Monitor.Length > 0 && !a.AutoTrack, AutoTrack=a.AutoTrack && a.Monitor.Length > 0, Corner=a.Corner, X=a.X, Y=a.Y, Scale=a.Scale });
            }
            if (result.Any(x => x.Tool == "rotary" && x.Monitor.Length > 0) &&
                result.Any(x => x.Tool.StartsWith("rotary") && x.Tool != "rotary" && x.Monitor.Length > 0))
                throw new ArgumentException("Choisis les rotaries regroupés ou séparés, pas les deux.");
            return result.ToArray();
        }

        // The settings saved by another version may name a display this one does not have (the DEV dash, the old Race
        // Dash): it alone is left out, the others are kept.
        public static DisplayAssignment[] Restore(DisplayAssignment[] saved)
        {
            var kept = new DisplayAssignment[0];
            foreach (var a in saved ?? new DisplayAssignment[0])
            {
                try { kept = Validate(kept.Concat(new[] { a }).ToArray()); }
                catch (ArgumentException) { }
            }
            return kept;
        }


        // Screen coordinates may be negative on monitors to the left/above the primary.
        // Clamp padding on small displays, never use the work area (taskbar must be covered).
        public static (int X, int Y, int W, int H) Place(int x,int y,int width,int height,string corner,bool full,int rows,bool identify=false,int offsetX=100,int offsetY=0,int scale=100)
        {
            if(width<1||height<1)throw new ArgumentException("Dimensions écran invalides.");
            if(full)return (x,y,width,height);
            int w=Math.Min(width,identify?120:Math.Max(1,Math.Max(260,width/4)*scale/100));
            int h=Math.Min(height,identify?110:Math.Max(1,Math.Max(82,rows*80)*scale/100));
            if(corner=="free" && !identify) return (x+(width-w)*offsetX/100,y+(height-h)*offsetY/100,w,h);
            int mx=Math.Min(12,(width-w)/2),my=Math.Min(12,(height-h)/2);
            return (corner.EndsWith("Right")?x+width-w-mx:x+mx,corner.StartsWith("bottom")?y+height-h-my:y+my,w,h);
        }
    }
}
