using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    private async void CaptureShaTinDistrict()
    {
        try
        {
            if(DisplayServer.GetName()=="headless")throw new Exception("Sha Tin captures require a rendered viewport");
            string folder=ProjectSettings.GlobalizePath("res://evidence/sha-tin-district");
            System.IO.Directory.CreateDirectory(folder);
            int count=0;
            void Press(Key key,bool shift=false)
            {
                using var e=new InputEventKey {Pressed=true,PhysicalKeycode=key,Keycode=key,ShiftPressed=shift};
                _UnhandledInput(e);
            }
            async Task Save(string name)
            {
                NoticeTime=0;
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
            Press(Key.Space);
            for(int i=0;i<4;i++)Press(Key.Left);
            if(!ChoosingFreeDrive || FreeDrivePlaces[FreeDrivePlace]!="Sha Tin Centre" || Bus!=null)
                throw new Exception("Expected the cold Sha Tin district picker");
            await Save("picker-game");
            Press(Key.F5);
            while(IsLoading)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(Bus==null || !HarbourDrive)throw new Exception("Sha Tin drive did not load");
            SetProcess(false);SetPhysicsProcess(false);
            UpdateCamera(1,true);
            await Save("sha-tin-cab");
            Press(Key.M);await Save("local-map");
            Press(Key.Enter);await Save("circuit");
            Press(Key.M);Press(Key.M,true);await Save("overview");Press(Key.M);
            Camera.Far=5100;
            foreach(var (key,name) in new[]{(Key.F5,"sha-tin-centre"),(Key.F6,"fo-tan"),(Key.F7,"university"),(Key.F8,"ma-on-shan")})
            {
                ShowRouteSelect();Press(key);SetCab(false);Bus.SetPaused(true);
                UpdateCamera(1,true);UpdateKowloonAreaCameraFog();
                await Save(name);
                if(key!=Key.F5)
                {
                    Press(Key.M);Press(Key.Enter);await Save(name+"-guide");Press(Key.M);
                }
            }
            ShowRouteSelect();Press(Key.F9);SetCab(false);Bus.SetPaused(true);
            UpdateCamera(1,true);await Save("tai-wai");
            Press(Key.M);Press(Key.Enter);await Save("district-loop");Press(Key.M);
            Hud.Visible=false;
            Camera.Fov=60;
            foreach(var (name,id,station) in new[]{("town-bridge","TD_60560",120),("tolo-crossing","TD_61208",245)})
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
            var bore=SourcePath("TD_62662","TD_62328");
            var approach=SourcePath("TD_60599");
            var outside=GradeReviewPoint(approach,approach.Zip(approach.Skip(1),(a,b)=>a.DistanceTo(b)).Sum()-24);
            var inside=GradeReviewPoint(bore,84);
            foreach(var (name,eye,aim) in new (string,Vector3,Vector3)[]{
                ("bypass-entrance",outside+Vector3.Up*2.5f,bore[2]+Vector3.Up*3.3f),
                ("bypass-interior",inside+Vector3.Up*2.5f,GradeReviewPoint(bore,118)+Vector3.Up*2.4f),
                ("shing-mun-river",new(1770,152,-9130),new(2220,0,-9675)),
                ("racecourse",new(2853,315,-10833),new(3538,0,-11542)),
                ("science-park",new(4510,146,-13630),new(4150,8,-14302)),
                ("ma-on-shan-waterfront",new(5480,154,-15010),new(6240,12,-14504))
            })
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
