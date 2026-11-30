// On-demand local API inventory. No getters, invocations, DLL loads, device writes or uploads.
using System;
using System.Linq;
using System.Reflection;
using System.Text;

namespace EnduranceManager.SimHub
{
    public static class UsbDisplayProbe
    {
        static readonly string[] TypeHints = { "vocore", "usbd480", "graphicaldash", "dashboarddevice", "dashboardinstance", "dashboardrenderer", "devicemanager", "devicedefinition", "displaydevice", "screenrenderer", "displayrenderer", "dashboardrender" };
        static readonly string[] MemberHints = { "dashboard", "display", "screen", "device", "browser", "render", "start", "stop", "select", "assign", "source", "frame", "enabled", "connect" };
        static bool Matches(string text,string[] hints) => hints.Any(h=>text.IndexOf(h,StringComparison.OrdinalIgnoreCase)>=0);
        public static string Collect()
        {
            var sb=new StringBuilder("Endurance Manager · inventaire USB SimHub (signatures seules)\r\n");
            var assemblies=AppDomain.CurrentDomain.GetAssemblies().Where(a=>a.GetName().Name.StartsWith("SimHub",StringComparison.OrdinalIgnoreCase)||a.GetName().Name.StartsWith("CefSharp",StringComparison.OrdinalIgnoreCase)).OrderBy(a=>a.GetName().Name).ToArray();
            int count=0;
            foreach(var a in assemblies) {
                var name=a.GetName();
                sb.AppendLine(name.Name+" "+name.Version);
                if(!name.Name.StartsWith("SimHub",StringComparison.OrdinalIgnoreCase))continue;
                Type[] types;
                try { types=a.GetTypes(); }
                catch(ReflectionTypeLoadException e) { types=e.Types.Where(t=>t!=null).ToArray(); }
                catch { continue; }
                foreach(var t in types.Where(t=>t!=null&&Matches(t.FullName??t.Name,TypeHints)).OrderBy(t=>t.FullName)) {
                    if(count++>=120||sb.Length>50000) { sb.AppendLine("Inventaire limité."); return sb.ToString(); }
                    sb.AppendLine("  "+t.FullName);
                    try {
                        const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly;
                        foreach(var p in t.GetProperties(flags).Where(p=>Matches(p.Name,MemberHints)).OrderBy(p=>p.Name).Take(14))
                            sb.AppendLine("    propriété "+p.PropertyType.Name+" "+p.Name+(p.GetSetMethod(true)!=null?" [set]":""));
                        foreach(var m in t.GetMethods(flags).Where(m=>!m.IsSpecialName&&Matches(m.Name,MemberHints)).OrderBy(m=>m.Name).Take(18))
                            sb.AppendLine("    méthode "+m.ReturnType.Name+" "+m.Name+"("+string.Join(", ",m.GetParameters().Select(p=>p.ParameterType.Name))+")");
                    } catch { sb.AppendLine("    métadonnées indisponibles"); }
                }
            }
            sb.AppendLine("Aucune instance interrogée. Aucun périphérique ouvert. Aucun appel d'API privée.");
            return sb.ToString();
        }
    }
}
