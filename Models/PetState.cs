using System;
using System.Windows;

namespace MyLittleDesktopCat.Models
{
    public enum PetState
    {
        IdleSit,
        Walk,
        Run,
        Jump,
        Land,
        Falling,
        Stretch,
        SleepCurl,
        Sleeping,
        WakeStretch,
        PawPlay,
        PickedUp,
        Petted,
        InvestigateIcon,
        ChaseCursor,
        ParachuteOpen,
        ParachuteGlide,
        ParachuteLand,
        PounceCrouch,
        IconPlay,
        PeekHide,
        LoafSit,
        Yawn,
        RollBelly,
        ChaseButterfly,
        EatTreat,
        StartleHop,
        ProwlStalk,
        GreetWave,
        MeowChat,
        KneadBiscuits,
        BringGift,
        WatchWork,
        NuzzleCheek
    }

    public enum CompanionMood
    {
        Playful,
        Cozy,
        Curious,
        Affectionate,
        Sleepy
    }

    public readonly record struct DesktopIconInfo(
        Point Center,
        Rect Bounds,
        bool IsFolder,
        string Label);

    public sealed class PetNeeds
    {
        public double Energy { get; set; } = 0.85;
        public double Curiosity { get; set; } = 0.50;
        public double Playfulness { get; set; } = 0.55;
        public double Affection { get; set; } = 0.60;

        public void Clamp()
        {
            Energy = Math.Clamp(Energy, 0.0, 1.0);
            Curiosity = Math.Clamp(Curiosity, 0.0, 1.0);
            Playfulness = Math.Clamp(Playfulness, 0.0, 1.0);
            Affection = Math.Clamp(Affection, 0.0, 1.0);
        }
    }
}
