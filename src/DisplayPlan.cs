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
        public string Corner { get; set; } = "topRight";
    }

    public static class DisplayPlan
    {
        public static readonly string[] Tools = { "wall", "rotary", "rotary1", "rotary2", "rotary3", "rotary4" };
        static readonly string[] Corners = { "topLeft", "topRight", "bottomLeft", "bottomRight" };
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
                result.Add(new DisplayAssignment { Tool=a.Tool, Monitor=a.Monitor, Auto=a.Auto && a.Monitor.Length > 0, Corner=a.Corner });
            }
            if (result.Any(x => x.Tool == "rotary" && x.Monitor.Length > 0) &&
                result.Any(x => x.Tool.StartsWith("rotary") && x.Tool != "rotary" && x.Monitor.Length > 0))
                throw new ArgumentException("Choisis les rotaries regroupés ou séparés, pas les deux.");
            return result.ToArray();
        }


        // Screen coordinates may be negative on monitors to the left/above the primary.
        // Clamp padding on small displays, never use the work area (taskbar must be covered).
        public static (int X, int Y, int W, int H) Place(int x,int y,int width,int height,string corner,bool full,int rows,bool identify=false)
        {
            if(width<1||height<1)throw new ArgumentException("Dimensions écran invalides.");
            if(full)return (x,y,width,height);
            int w=Math.Min(width,identify?120:Math.Max(260,width/4));
            int h=Math.Min(height,identify?110:Math.Max(82,rows*80));
            int mx=Math.Min(12,(width-w)/2),my=Math.Min(12,(height-h)/2);
            return (corner.EndsWith("Right")?x+width-w-mx:x+mx,corner.StartsWith("bottom")?y+height-h-my:y+my,w,h);
        }
    }
}
