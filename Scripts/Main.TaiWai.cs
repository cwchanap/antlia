using Godot;
using System;

public partial class Main
{
    // Authored landmarks, kept separate from the surveyed LandsD building inventory.
    private void BuildTaiWaiArrival()
    {
        var arrival=new Node3D {Name="TaiWaiArrival"};
        AddChild(arrival);
        // The Che Kung Miu Road roundabout has a clear island inside the two signed paths.
        var marker=new Node3D {Name="TaiWaiIsland",Position=new(658,ShaTinGroundHeight(new(658,-8507)),-8507),
            Rotation=new(0,.98f,0)};
        arrival.AddChild(marker);
        Box(marker,new(0,.1f,0),new(15,1.5f,6),"888776",true);
        Box(marker,new(0,1,0),new(15.4f,.7f,6.4f),"40613e");
        Box(marker,new(0,2.5f,0),new(11,3.2f,1),"884e41");
        Box(marker,new(0,4.2f,0),new(11.6f,.28f,1.6f),"d3c7aa");
        Label(marker,"大 圍     TAI WAI",new(0,2.76f,.53f),.022f,54);
    }

    private void CheckTaiWaiArrival()
    {
        var site=GetNode<Node3D>("TaiWaiArrival/TaiWaiIsland");
        var at=new Vector2(site.Position.X,site.Position.Z);
        if(!site.Position.IsFinite())throw new Exception("Missing terrain under Tai Wai landmark");
        const float radius=9;
        foreach(var road in _shaTinRoads)
        for(int i=1;i<road.Points.Count;i++)
        {
            var a=road.Points[i-1];var b=road.Points[i];
            var near=Geometry2D.GetClosestPointToSegment(at,new(a.X,a.Z),new(b.X,b.Z));
            if(at.DistanceTo(near)<radius+road.Width/2)
                throw new Exception("Tai Wai scenery encroaches on "+road.Id);
        }
        GD.Print("ANTILA_TAI_WAI_OK: island marker clear of Sha Tin roads");
    }
}
