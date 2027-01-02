using Godot;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    // Use the same lane and heading as the reviewed drive starts, without
    // selecting their itinerary. Nathan Road has its own local road model.
    private static readonly (string Place,int Drive)[] RoamStarts={
        ("Tsim Sha Tsui",-1),("Mong Kok",5),("Hung Hom",0),("Wan Chai",3),
        ("Kai Tak",KaiTakDriveIndex),("Tsuen Wan",10),("Sham Tseng",11),("Tai Wai",SunTinWaiIndex),
        ("Sha Tin Centre",ShaTinCentreIndex),("Fo Tan",FoTanIndex),
        ("University Station",UniversityIndex),("Ma On Shan",MaOnShanIndex),
        ("Tseung Kwan O",TseungKwanOIndex),("Hang Hau",HangHauIndex),
        ("Tiu Keng Leng",TiuKengLengIndex),("Po Lam",PoLamIndex),
        ("Sai Kung Town",SaiKungTownIndex),("HKUST",HkustIndex),
        ("Pak Tam Chung",PakTamChungIndex),("Pak Sha Wan",PakShaWanIndex),
        ("Tai Po Market",TaiPoMarketIndex),("Tai Mei Tuk",TaiMeiTukIndex),
        ("Tai Wo",TaiWoIndex),("Pak Shek Kok",PakShekKokIndex),
        ("Kennedy Town",KennedyTownIndex),("North Point",NorthPointIndex),
        ("Aberdeen",AberdeenIndex),("Stanley",StanleyIndex),
        ("Route Twisk",RouteTwiskIndex),("Tai Lam Tunnel",TaiLamIndex),
        ("Tsing Lung Tau",TsingLungTauIndex),("Sunny Bay",SunnyBayIndex),
        ("Tuen Mun",TuenMunIndex),("Lam Tei",LamTeiIndex),
        ("Tuen Mun Ferry Pier",FerryPierIndex),("Chek Lap Kok Link",ChekLapKokIndex)
    };
    internal readonly List<string> FreeDrivePlaces=new();
    private readonly List<(Vector3 Position,float Heading)> _roamPoses=new();
    internal int FreeDrivePlace {get;private set;}
    internal Key? FreeDriveCircuitKey
    {
        get
        {
            if(!HasShaTinDistrict)return null;
            int tour=System.Array.FindIndex(DistrictTours,t=>t.Start==FreeDrivePlaces[FreeDrivePlace]);
            return tour<0?null:FreeDriveShortcuts.Single(s=>s.Drive==ShaTinCentreIndex+tour).Key;
        }
    }
    internal bool Roaming=>HarbourDrive && ActiveFreeDriveGuide==null;
    internal (Vector3 Position,float Heading) FreeDrivePose=>_roamPoses[FreeDrivePlace];

    internal Vector3 PlacePosition(int place)=>_roamPoses[place].Position;

    private void LoadFreeDriveStarts()
    {
        foreach(var (place,drive) in RoamStarts)
        {
            if(drive>=0 && !HasHarbourDrive(drive))continue;
            FreeDrivePlaces.Add(place);
            _roamPoses.Add(drive<0?(Map.At(22,-7.3f),Map.Heading(22)):
                HarbourStart(_harbourRoutes[drive].Points,0,_harbourRouteSources[drive],-1));
        }
    }

    private void LaunchRoaming()=>LaunchDrive(FreeDrivePlaces[FreeDrivePlace],BeginRoaming);

    private void BeginRoaming()
    {
        var pose=FreeDrivePose;
        bool cab=Menu?StartInCab:CabView; // a reset keeps the view in use
        Screen=AppScreen.Driving;Paused=MapOpen=Abandoned=false;
        _freeDriveGuide=null;
        StartOffDuty(pose.Position,pose.Heading,cab);
        ShowNotice(FreeDrivePlaces[FreeDrivePlace],"map-pin");
    }

    // Vehicle tiles, starting points and Drive. The guided drive keys work here too.
    private void FreeDriveInput(InputEvent e,Vector2? at)
    {
        if(at is {} point)
        {
            if(Hud.FreeStartButton.HasPoint(point)){LaunchRoaming();return;}
            for(int i=0;i<FreeDrivePlaces.Count;i++)
                if(Hud.PlaceButton(i).HasPoint(point)){FreeDrivePlace=i;return;}
        }
        if(VehicleMenuInput(e))return;
        if(e.IsActionPressed("confirm"))LaunchRoaming();
        else if(e.IsActionPressed("pause"))Back();
        else if(Arrow(e) is var turn && turn!=0)FreeDrivePlace=Mathf.PosMod(FreeDrivePlace+turn,FreeDrivePlaces.Count);
        else TryFreeDriveShortcut(e);
    }
}
