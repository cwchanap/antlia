using Godot;
using System;
using System.Collections.Generic;
using System.IO;

public partial class Main
{
    private bool BeforeKowloonGradeReview {get;set;}

    private static Vector3 GradeReviewPoint(List<Vector3> path,float distance)
    {
        for(int i=1;i<path.Count;i++)
        {
            var span=path[i]-path[i-1];
            float length=span.Length();
            if(distance<=length)return path[i-1]+span*(distance/length);
            distance-=length;
        }
        return path[^1];
    }

    private async void CaptureKowloonGrades()
    {
        try
        {
            if(DisplayServer.GetName()=="headless")throw new Exception("The Kowloon grade review needs a rendered viewport");
            SelfTest=true;SetProcess(false);SetPhysicsProcess(false);SetProcessUnhandledInput(false);
            Bus.SetPaused(true);Bus.Model.Visible=false;Hud.Visible=false;
            Camera.Fov=56;
            var directory=ProjectSettings.GlobalizePath("res://evidence/kowloon-grade-polish");
            Directory.CreateDirectory(directory);
            var shots=new (string Name,string[] Roads,float From,float Look,float Lane)[] {
                ("austin-westbound-approach",new[]{"-TD_260902","-TD_260906"},17,26,-1.8f),
                ("austin-portal",new[]{"-TD_260907","-TD_105608"},93,26,-1.8f),
                ("austin-tunnel-fork",new[]{"-TD_105608","-TD_260961"},9,24,-1.65f),
                ("lin-cheung-northbound",new[]{"-TD_260969","-TD_260974"},8,24,-1.65f),
                ("shun-lee-westbound",new[]{"-TD_101784","-TD_101949"},28,25,-1.4f),
                ("shun-lee-eastbound",new[]{"-TD_101952","-TD_101781","-TD_101954","-TD_99993"},142,25,0),
                ("shun-lee-k51-fork",new[]{"-TD_101952","-TD_101781","-TD_101954"},207,25,0),
                ("shun-lee-k51-deck",new[]{"-TD_101781","-TD_101954"},9,23,0),
            };
            foreach(var (name,roads,from,look,lane) in shots)
            {
                var path=SourcePath(roads);
                var ground=GradeReviewPoint(path,from);
                var forward=(GradeReviewPoint(path,from+2)-ground).Normalized();
                var position=ground+forward.Cross(Vector3.Up).Normalized()*lane;
                EnsureBuildingsAt(position);
                Camera.Position=position+Vector3.Up*2.55f;
                Camera.LookAt(GradeReviewPoint(path,from+look)+Vector3.Up*2.05f);
                UpdateKowloonAreaCameraFog();
                for(int frame=0;frame<4;frame++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                RenderingServer.ForceDraw(false);
                using var image=GetViewport().GetTexture().GetImage();
                var prefix=BeforeKowloonGradeReview?"before-":"after-";
                var file=Path.Combine(directory,prefix+name+".png");
                if(image.IsEmpty() || image.SavePng(file)!=Error.Ok)throw new Exception($"Could not save {file}");
            }
            GD.Print($"ANTILA_KOWLOON_GRADE_CAPTURE_OK: {shots.Length} matched driving views");
            QuitGame();
        }
        catch(Exception error){GD.PushError($"ANTILA_KOWLOON_GRADE_CAPTURE_FAILED: {error}");QuitGame(1);}
    }
}
