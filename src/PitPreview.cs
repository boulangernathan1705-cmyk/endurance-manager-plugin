// Temporary DEV-only Imola experiment from the retained proposal of 4 December 2026.
// Not a catalogue record. No disk writes, cleanup, network or administrative validation.
using System;
namespace EnduranceManager.SimHub
{
    public static class PitPreview
    {
        public const string Track="Autodromo Enzo e Dino Ferrari";
        public const double Length=4900.67431640625;
        public const double Separation=4493.04, Entry=4570.84, Exit=220.72, Junction=327.14;
        public const string Revision="imola-dev-candidate-e3ac0ff866b2";
        public static bool Matches(string track,double length) => !double.IsNaN(length)&&!double.IsInfinity(length)&&PitMemory.Key(track,length)==PitMemory.Key(Track,Length)&&Math.Abs(length-Length)<=.5;
        public static object Answer(string track,double length)
        {
            if(!Matches(track,length))return null;
            return new {entry=Entry,span=Length-Entry+Exit,slipIn=Entry-Separation,slipOut=Junction-Exit,validated=false,preview=true,revision=Revision};
        }
    }
}
