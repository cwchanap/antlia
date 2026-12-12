using Godot;
using System;

public partial class Main
{
    // Authored landmarks, kept separate from the surveyed LandsD building inventory.
    private void BuildTaiWaiArrival()
    {
        var arrival=new Node3D {Name="TaiWaiArrival"};
        AddChild(arrival);
        var material=new StandardMaterial3D {
            AlbedoTexture=GD.Load<Texture2D>("res://Assets/Textures/building-facades.png"),Roughness=.9f};
        var sites=new (int X,int Z,int Storeys,string Trim)[]{
            (740,-8524,16,"8a5753"),(793,-8475,12,"637777"),(722,-8584,22,"8a5753"),
            (596,-8530,14,"568484"),(571,-8487,18,"568484")};
        foreach(var (x,z,storeys,trim) in sites)
        {
            // Sink the plinth to the lowest corner and start the first floor above all four.
            float low=ShaTinGroundHeight(new(x,z)),high=low;
            foreach(int dx in new[]{-13,13})foreach(int dz in new[]{-13,13})
            {
                float y=ShaTinGroundHeight(new(x+dx,z+dz));
                low=Mathf.Min(low,y);high=Mathf.Max(high,y);
            }
            var block=new Node3D {Position=new(x,high+4,z)};
            arrival.AddChild(block);
            float plinth=block.Position.Y-low+1,height=3*storeys;
            Box(block,new(0,-plinth/2,0),new(26,plinth,26),"a59a82",true);
            Box(block,new(0,-.36f,0),new(26.4f,.72f,26.4f),trim);
            Box(block,new(0,height/2,0),new(23.9f,height,23.9f),"c2bdae",true);
            Box(block,new(0,height,0),new(24.6f,1.2f,24.6f),"d3ccbb");
            Box(block,new(0,height+2,0),new(9,4,8),trim);
            // Each quadrant of the shared atlas holds two floors and two window bays.
            using var walls=new SurfaceTool();
            walls.Begin(Mesh.PrimitiveType.Triangles);
            for(int face=0;face<4;face++)
            {
                var normal=Vector3.Back.Rotated(Vector3.Up,face*Mathf.Pi/2);
                var across=Vector3.Up.Cross(normal);
                for(int col=0;col<4;col++)
                for(int row=0;row<storeys/2;row++)
                {
                    var origin=normal*12+across*(6*col-12)+Vector3.Up*(6*row);
                    void Corner(int u,int v)
                    {
                        walls.SetNormal(normal);
                        walls.SetUV(new(.006f+.488f*u,.506f+.488f*(1-v)));
                        walls.AddVertex(origin+6*(across*u+Vector3.Up*v));
                    }
                    Corner(0,0);Corner(0,1);Corner(1,0);
                    Corner(1,0);Corner(0,1);Corner(1,1);
                }
                Box(block,normal*12+Vector3.Up*height/2,new(1.1f,height,1.1f),trim);
            }
            block.AddChild(new MeshInstance3D {Mesh=walls.Commit(),MaterialOverride=material});
        }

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
        var arrival=GetNode<Node3D>("TaiWaiArrival");
        foreach(Node3D site in arrival.GetChildren())
        {
            var at=new Vector2(site.Position.X,site.Position.Z);
            if(!site.Position.IsFinite())throw new Exception("Missing terrain under Tai Wai landmark");
            float radius=site.Name=="TaiWaiIsland"?9:19;
            foreach(var road in _shaTinRoads)
            for(int i=1;i<road.Points.Count;i++)
            {
                var a=road.Points[i-1];var b=road.Points[i];
                var near=Geometry2D.GetClosestPointToSegment(at,new(a.X,a.Z),new(b.X,b.Z));
                if(at.DistanceTo(near)<radius+road.Width/2)
                    throw new Exception("Tai Wai scenery encroaches on "+road.Id);
            }
        }
        GD.Print($"ANTILA_TAI_WAI_OK: {arrival.GetChildCount()} authored landmarks clear of Sha Tin roads");
    }
}
