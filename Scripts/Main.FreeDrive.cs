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
        ("Pak Tam Chung",PakTamChungIndex),("Pak Sha Wan",PakShaWanIndex)
    };
    internal readonly List<string> FreeDrivePlaces=new();
    private readonly List<(Vector3 Position,float Heading)> _roamPoses=new();
    internal bool ChoosingFreeDrive {get;private set;}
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

    private void LoadFreeDriveStarts()
    {
        foreach(var (place,drive) in RoamStarts)
        {
            if(drive>=0 && !HasHarbourDrive(drive))continue;
            FreeDrivePlaces.Add(place);
            _roamPoses.Add(drive<0?(Map.At(22,-7.3f),Map.Heading(22)):
                HarbourStart(_harbourRoutes[drive].Points,0,_harbourRouteSources[drive][0],-1));
        }
    }

    private void LaunchRoaming()=>LaunchDrive($"Free drive    {FreeDrivePlaces[FreeDrivePlace]}",BeginRoaming);

    private void BeginRoaming()
    {
        var pose=FreeDrivePose;
        bool cab=!Menu && CabView;
        ChoosingFreeDrive=Menu=Briefing=Paused=Complete=MapOpen=Abandoned=false;
        _freeDriveGuide=null;
        StartOffDuty(pose.Position,pose.Heading,cab);
        ShowNotice($"Free drive   •   {FreeDrivePlaces[FreeDrivePlace]}   •   M for local map");
    }

    // Route select with the free drive card selected, where the guided drive keys work. For checks and captures.
    private void ShowFreeDriveCard(){ShowRouteSelect();ChoosingFreeDrive=true;}

    private bool FreeDriveMenuInput(InputEvent e)
    {
        if(e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} click)
        {
            var at=Hud.Virtual(click.Position);
            if(Hud.FreeCard.HasPoint(at)){ChoosingFreeDrive=true;return true;}
            if(!ChoosingFreeDrive)return false;
            if(Hud.FreeStartButton.HasPoint(at)){LaunchRoaming();return true;}
            for(int i=0;i<FreeDrivePlaces.Count;i++)
                if(Hud.PlaceButton(i).HasPoint(at)){FreeDrivePlace=i;return true;}
        }
        if(e is InputEventKey {Pressed:true,Echo:false,Keycode:Key.Space})
        {
            ChoosingFreeDrive=true;return true;
        }
        if(!ChoosingFreeDrive)return false;
        if(VehicleMenuInput(e))return true;
        if(e.IsActionPressed("confirm")){LaunchRoaming();return true;}
        if(e.IsActionPressed("pause")){ChoosingFreeDrive=false;return true;}
        if(e is InputEventKey {Pressed:true,Keycode:Key.Left or Key.Right} arrow)
        {
            int count=FreeDrivePlaces.Count;
            FreeDrivePlace=(FreeDrivePlace+(arrow.Keycode==Key.Right?1:-1)+count)%count;
            return true;
        }
        return false;
    }
}
