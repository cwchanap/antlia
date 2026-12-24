using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    private async void CaptureDistrict()
    {
        try
        {
            bool east=OS.GetCmdlineUserArgs().Contains("--tseung-kwan-o-review");
            if(DisplayServer.GetName()=="headless")throw new Exception("District captures require a rendered viewport");
            string folder=ProjectSettings.GlobalizePath(east?"res://evidence/tseung-kwan-o":"res://evidence/sha-tin-district");
            System.IO.Directory.CreateDirectory(folder);
            int count=0;
            void Press(Key key,bool shift=false)
            {
                using var e=new InputEventKey {Pressed=true,PhysicalKeycode=key,Keycode=key,ShiftPressed=shift};
                _UnhandledInput(e);
            }
            async Task Save(string name,bool showNotice=false)
            {
                if(!showNotice)NoticeTime=0;
                if(Bus!=null)Bus.SetPaused(true);
                for(int frame=0;frame<2;frame++)
                {
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    Hud.QueueRedraw();
                    RenderingServer.ForceDraw(false);
                }
                using var image=GetViewport().GetTexture().GetImage();
                if(image.IsEmpty() || image.SavePng($"{folder}/{name}.png")!=Error.Ok)throw new Exception("Capture failed "+name);
                GD.Print("ANTILA_DISTRICT_VIEW: "+name);
                count++;
            }
            SelfTest=true;
            ShowScreen(AppScreen.Routes);
            if(east)await Save("drive-select");
            ShowScreen(AppScreen.FreeDrive);
            string first=east?"Tseung Kwan O":"Sha Tin Centre";
            for(int i=0;i<FreeDrivePlaces.Count && FreeDrivePlaces[FreeDrivePlace]!=first;i++)Press(Key.Left);
            if(Screen!=AppScreen.FreeDrive || FreeDrivePlaces[FreeDrivePlace]!=first || Bus!=null)
                throw new Exception("Expected a cold start at "+first);
            await Save("picker-game");
            if(east)
            {
                foreach(string name in new[]{"hang-hau","tiu-keng-leng","po-lam"})
                {
                    Press(Key.Right);await Save(name+"-picker");
                }
                for(int i=0;i<3;i++)Press(Key.Left);
            }
            Press(east?Key.F1:Key.F5);
            while(IsLoading)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(Bus==null || !HarbourDrive)throw new Exception("District drive did not load");
            SetProcess(false);SetPhysicsProcess(false);
            UpdateCamera(1,true);
            if(east)await Save("tseung-kwan-o-launch",showNotice:true);
            await Save(east?"tseung-kwan-o-cab":"sha-tin-cab");
            Press(Key.M);await Save("local-map");
            Press(Key.Enter);await Save("circuit");
            Press(Key.M);Press(Key.M,true);await Save("overview");Press(Key.M);
            Camera.Far=5100;
            var starts=east?new[]{(Key.F1,"tseung-kwan-o"),(Key.F2,"hang-hau"),(Key.F3,"tiu-keng-leng"),(Key.F4,"po-lam")}:
                new[]{(Key.F5,"sha-tin-centre"),(Key.F6,"fo-tan"),(Key.F7,"university"),(Key.F8,"ma-on-shan"),(Key.F9,"tai-wai")};
            foreach(var (key,name) in starts)
            {
                ShowScreen(AppScreen.FreeDrive);Press(key);Bus.SetPaused(true);
                if(key==Key.F2)
                {
                    SetCab(true);UpdateCamera(1,true);await Save("hang-hau-cab");
                }
                SetCab(false);
                UpdateCamera(1,true);UpdateKowloonAreaCameraFog();
                await Save(name);
                if(key!=starts[0].Item1)
                {
                    Press(Key.M);Press(Key.Enter);await Save(key==Key.F9?"district-loop":name+"-guide");Press(Key.M);
                }
            }
            Hud.Visible=false;
            Camera.Fov=60;
            var streets=east?new[]{("cross-bay-deck","TD_278115",422),("hill-road","TD_101969",265),
                    ("po-yap-road","TD_100649",64),("sheung-ning-road","TD_100300",72),("kowloon-connection","TD_100358",68)}:
                new[]{("town-bridge","TD_60560",120),("tolo-crossing","TD_61208",245)};
            foreach(var (name,id,station) in streets)
            {
                var road=HarbourRoads[_harbourRoadIndex[id]];
                var at=GradeReviewPoint(road.Points,station);
                var forward=(GradeReviewPoint(road.Points,station+1)-at).Normalized();
                var pose=Basis.LookingAt(forward,Vector3.Up);
                var lane=at-pose.X*BusLaneCenterOffset(road.Width,road.Elevated);
                PrepareWorldAt(lane);
                Bus.GlobalTransform=new(pose,lane+Vector3.Up*.045f);
                Camera.Position=lane+pose*new Vector3(9,5,-16);
                Camera.LookAt(lane+pose*new Vector3(-2,2,0));UpdateKowloonAreaCameraFog();
                await Save(name);
            }
            Bus.Model.Visible=false;
            if(east)
            {
                // Read the bilingual boards from a bus lane, including any
                // intervening streetlights or trees.
                foreach(var (name,node) in new[]{("po-ning-road","PoNingEast"),("sau-mau-ping-road","SauMauPingEast")})
                {
                    var sign=GetNode<Node3D>("KowloonAreaWayfinding/"+node).GlobalTransform;
                    var eye=sign*new Vector3(5.7f,2.3f,23);
                    PrepareWorldAt(eye);
                    Camera.Position=eye;Camera.LookAt(sign*new Vector3(5.7f,2.1f,-3));UpdateKowloonAreaCameraFog();
                    await Save(name);
                }
            }
            var bore=east?SourcePath("TD_278109"):SourcePath("TD_62662","TD_62328");
            var approach=SourcePath(east?"TD_278108":"TD_60599");
            var outside=GradeReviewPoint(approach,approach.Zip(approach.Skip(1),(a,b)=>a.DistanceTo(b)).Sum()-24);
            var inside=GradeReviewPoint(bore,84);
            var views=east?new (string,Vector3,Vector3)[]{
                ("highway-entrance",outside+Vector3.Up*2.5f,bore[2]+Vector3.Up*3.3f),
                ("highway-interior",inside+Vector3.Up*2.5f,GradeReviewPoint(bore,118)+Vector3.Up*2.4f),
                ("tong-yin-street",new(8500,60,-832),new(8590,-2,-797)),
                ("cross-bay-link",new(9460,78,534),new(9275,10,240)),
                ("bridge-turn",new(9926,29,284),new(9960,0,327)),
                ("junk-bay",new(9800,237,1120),new(9000,18,-1150)),
                ("town-centre",new(9190,216,-711),new(9040,25,-1510)),
                ("hang-hau-centre",new(9875,185,-1980),new(9510,10,-2520)),
                ("po-lam-valley",new(7765,255,-3560),new(8750,12,-2970))
            }:new (string,Vector3,Vector3)[]{
                ("bypass-entrance",outside+Vector3.Up*2.5f,bore[2]+Vector3.Up*3.3f),
                ("bypass-interior",inside+Vector3.Up*2.5f,GradeReviewPoint(bore,118)+Vector3.Up*2.4f),
                ("shing-mun-river",new(1770,152,-9130),new(2220,0,-9675)),
                ("racecourse",new(2853,315,-10833),new(3538,0,-11542)),
                ("science-park",new(4510,146,-13630),new(4150,8,-14302)),
                ("ma-on-shan-waterfront",new(5480,154,-15010),new(6240,12,-14504))
            };
            foreach(var (name,eye,aim) in views)
            {
                PrepareWorldAt(eye);
                Camera.Position=eye;Camera.LookAt(aim);UpdateKowloonAreaCameraFog();
                await Save(name);
            }
            GD.Print($"ANTILA_DISTRICT_CAPTURE_OK: {count} rendered views");
            QuitGame();
        }
        catch(Exception error){GD.PushError("ANTILA_DISTRICT_CAPTURE_FAILED: "+error);QuitGame(1);}
    }
}
