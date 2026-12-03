using System;
using System.Diagnostics;
namespace EnduranceManager.SimHub.Replay
{
    static class BrightnessChecks
    {
        public static bool Run()
        {
            long now=0;
            var b=new DisplayBrightness(()=>now);
            bool ok=DisplayBrightness.Target(false,80,45,0)==80
                &&DisplayBrightness.Target(true,100,45,0)==45
                &&DisplayBrightness.Target(true,100,45,1)==100
                &&DisplayBrightness.Target(true,100,45,null)==100
                &&DisplayBrightness.Target(true,100,45,double.NaN)==100
                &&DisplayBrightness.Shade(100)=="#00000000"
                &&b.Read(false,100,45,null)==100;
            now+=Stopwatch.Frequency;
            ok &= b.Read(true,100,45,0)==80;
            now+=3*Stopwatch.Frequency;
            ok &= b.Read(true,100,45,0)==45;
            now+=Stopwatch.Frequency;
            ok &= b.Read(true,100,45,null)==65;
            Console.WriteLine(ok?"OK luminosité":"ÉCHEC luminosité");
            return ok;
        }
    }
}
