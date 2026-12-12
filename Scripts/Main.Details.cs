using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

public partial class Main
{
    // The kit exports all fittings at their local pivots. Share its meshes, including their materials.
    private readonly Dictionary<string,Mesh> _fittings=new();
    private readonly Dictionary<(string Part,int X,int Z,uint Layer),List<Transform3D>> _fittingBatches=new();
    private MeshInstance3D _speedNeedle=null!,_steerNeedle=null!;
    private MeshInstance3D _boardingLamps=null!,_brakeLenses=null!,_reversingLenses=null!;
    private readonly List<Label3D> _sideBlinds=new();

    private void LoadFittings()
    {
        if(SelfTest)_peopleRandom=new Random(1024);
        _nextResident=_peopleRandom.Next(8);
        foreach(string asset in new[]{"detail-kit","city-people"})
        {
            var kit=InstantiateAsset(asset);
            foreach(var item in kit.GetChildren().OfType<MeshInstance3D>())_fittings.Add(item.Name,item.Mesh);
            kit.Free();
        }
    }

    private MeshInstance3D Fit(Node3D parent,string part,Vector3 position=default)
    {
        var item=new MeshInstance3D {Name=part,Mesh=_fittings[part],Position=position};
        parent.AddChild(item);
        return item;
    }

    private void FitBus()
    {
        Fit(Bus.Model,"Coachwork");
        var body=Bus.Model.FindChildren("bus_Body*","MeshInstance3D",true,false).Cast<MeshInstance3D>().Single();
        // Only tint the body panes. The door leaves have their own moving glass and trim.
        for(int i=0;i<body.Mesh.GetSurfaceCount();i++)
            if(body.Mesh.SurfaceGetMaterial(i) is StandardMaterial3D material && material.ResourceName.StartsWith("Antila_blue smoked glazing"))
                body.SetSurfaceOverrideMaterial(i,new StandardMaterial3D {
                    Transparency=BaseMaterial3D.TransparencyEnum.Alpha,AlbedoColor=new Color(.08f,.19f,.22f,.14f),Roughness=.24f});
        Fit(Bus.Model,"WindowFilm");
        Fit(Bus.Model,"Saloon");
        _boardingLamps=Fit(Bus.Model,"BoardingLamps");
        _brakeLenses=Fit(Bus.Model,"BrakeLenses");
        _reversingLenses=Fit(Bus.Model,"ReversingLenses");
        UpdateBusLamps();
        Seat("Driver",new(.734f,1.25f,-4.492f));
        void Seat(string model,Vector3 at)
        {
            var rider=Fit(Bus.Model,model,at);
            rider.Rotation=new(0,Mathf.Pi,0);
            rider.VisibilityRangeEnd=75;
        }
        // Decorative occupants are independent from the timed service's boarding totals.
        foreach(var (row,side,index) in new[]{(0,1,2),(1,-1,3),(2,1,0),(4,-1,1),(6,1,3),(7,-1,0),(8,1,1)})
            Seat("Rider"+index,new(side*.893f,2.916f,row*.965f-4.515f));
        Seat("Rider1",new(-.85f,1.243f,2.238f));
        Seat("Rider3",new(.85f,1.243f,-1.62f));
        foreach(var wheel in Bus.Model.FindChildren("Wheel_*","Node3D",true,false).Cast<Node3D>())
        {
            // Undo the imported cylinder's axis conversion once. The cap then spins with the tyre.
            var side=Math.Sign(wheel.Position.X);
            var outer=new Transform3D(new Basis(Vector3.Up,side>0?0:Mathf.Pi),wheel.Position+Vector3.Right*(side*.159f));
            Fit(wheel,"Hub").Transform=wheel.Transform.AffineInverse()*outer;
        }
        foreach(var door in Bus.Model.FindChildren("Door_*","Node3D",true,false).Cast<Node3D>())Fit(door,"DoorTrim");
        Label(Bus.Model,"HK 1024",new(0,.57f,5.47f),.0026f,42).Modulate=new("151918");
        foreach(int side in new[]{-1,1})
        {
            var fleet=Label(Bus.Model,"九 龍    •    K O W L O O N",new(side*1.313f,2.575f,.11f),.0035f,42);
            fleet.Rotation=new(0,side*Mathf.Pi/2,0);
            var sign=Label(Bus.Model,"",new(side*1.328f,2.561f,-3.031f),.0032f,42);
            sign.Rotation=fleet.Rotation;
            sign.Modulate=new("ffc452");
            _sideBlinds.Add(sign);
        }
    }

    private void UpdateBusLamps()
    {
        _boardingLamps.Visible=Bus.DoorInterlock;
        _brakeLenses.Visible=Bus.Braking || Bus.DoorInterlock;
        _reversingLenses.Visible=Bus.Reverse;
    }

    private void BatchFitting(string part,Basis basis,Vector3 at,uint layer=1)
    {
        var key=(part,Mathf.FloorToInt(at.X/192),Mathf.FloorToInt(at.Z/192),layer);
        if(!_fittingBatches.TryGetValue(key,out var batch))_fittingBatches.Add(key,batch=new());
        batch.Add(new(basis,at));
    }

    private void FinishFittings()
    {
        var fittings=new Node3D {Name="StreetFittings"};
        AddChild(fittings);
        foreach(var ((part,x,z,layer),items) in _fittingBatches)
        {
            var batch=new MultiMesh {TransformFormat=MultiMesh.TransformFormatEnum.Transform3D,
                Mesh=_fittings[part],InstanceCount=items.Count};
            for(int i=0;i<items.Count;i++)batch.SetInstanceTransform(i,items[i]);
            fittings.AddChild(new MultiMeshInstance3D {Name=$"{part}_{x}_{z}",Multimesh=batch,Layers=layer,
                VisibilityRangeEnd=layer==2?420:265,VisibilityRangeEndMargin=25,
                CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
        }
        GD.Print("ANTILA_FITTINGS: "+string.Join(", ",_fittingBatches.GroupBy(row=>row.Key.Part)
            .Select(group=>$"{group.Key} {group.Sum(row=>row.Value.Count)}"))+$" in {_fittingBatches.Count} batches");
        _fittingBatches.Clear();
    }

    private void FitShops(JsonElement building,Vector2[] ring)
    {
        // Model alternating 10 m shop bays from Tools/model_government_buildings.py.
        int id=building.GetProperty("id").GetInt32();
        if(id%3==1 || id==323260 || building.TryGetProperty("base_height",out _) ||
            building.TryGetProperty("underpass_supports",out _) || !building.TryGetProperty("frontage",out var front))return;
        for(int edge=0;edge<ring.Length;edge++)
        {
            var delta=ring[(edge+1)%ring.Length]-ring[edge];
            if(delta.LengthSquared()<36 || !front[edge].GetBoolean())continue;
            var axis=new Vector3(-delta.X,0,-delta.Y).Normalized();
            var basis=new Basis(axis,Vector3.Up,axis.Cross(Vector3.Up));
            float length=delta.Length();
            for(int offset=0;offset+6<=length;offset+=20)
            {
                int variant=(id%6+edge+offset/20)%6;
                var center=offset+Math.Min(5,(length-offset)*.5f);
                var origin=new Vector3(ring[edge].X,0,ring[edge].Y)-axis*center;
                BatchFitting(variant%2==0?"Jade":"Coral",basis,origin+Vector3.Up*3.3f);
                if(variant%3!=0)BatchFitting("Condenser",basis,origin+axis*1.69f+Vector3.Up*4.16f);
            }
        }
    }

    private static StandardMaterial3D Formwork()=>new() {
        AlbedoTexture=GD.Load<Texture2D>("res://Assets/Textures/detail-concrete.png"),
        Roughness=.94f,Uv1Triplanar=true,Uv1Scale=Vector3.One*.35f
    };

    private void FitTunnel(List<Vector3> points,float width)
    {
        float station=0,next=7;
        for(int i=1;i<points.Count;i++)
        {
            var a=points[i-1];var b=points[i];
            var length=a.DistanceTo(b);
            if(length<.01f)continue;
            var basis=Basis.LookingAt(b-a,Vector3.Up);
            var wall=basis.X*(width*.5f);
            foreach(int sign in new[]{-1,1})
            {
                var run=new Basis(-sign*basis.X,basis.Y,-sign*basis.Z*length);
                BatchFitting("WallRun",run,(a+b)*.5f+wall*sign,2);
            }
            while(next<=station+length)
            {
                var p=a.Lerp(b,(next-station)/length);
                BatchFitting("WallLight",basis,p-wall,2);
                BatchFitting("WallLight",new(-basis.X,basis.Y,-basis.Z),p+wall,2);
                if(next%90==7)BatchFitting("ServiceBox",basis,p-wall,2);
                BatchFitting("CrossBeam",new(basis.X*(width/9.1f),basis.Y,basis.Z),p,2);
                next+=15;
            }
            station+=length;
        }
    }

    private void FitDeck(List<Vector3> points,float width)
    {
        // Keep the seam ends inboard of tapered shoulders and shared carriageway edges.
        float station=0,next=8;
        for(int i=1;i<points.Count;i++)
        {
            var a=points[i-1];var b=points[i];
            float length=a.DistanceTo(b);
            if(length<.01f)continue;
            while(next<=station+length)
            {
                var basis=Basis.LookingAt(b-a,Vector3.Up);
                var p=a.Lerp(b,(next-station)/length);
                if(p.Y>.32f)
                {
                    if(next%32==8)BatchFitting("DeckJoint",new(basis.X*(width*.82f),basis.Y,basis.Z),p);
                    foreach(int sign in new[]{-1,1})
                    {
                        var edge=p+basis.X*(sign*width*.405f);
                        BatchFitting("RoadStud",basis,edge);
                        if(next%32==24)BatchFitting("DeckDrain",basis,edge-basis.Z);
                    }
                }
                next+=8;
            }
            station+=length;
        }
    }

    private void CheckFittings()
    {
        CheckPedestrians();
        PoseSteering(0);
        var axle=_steeringWheel.Basis.Y;
        foreach(float turn in new[]{-.4f,.4f})
        {
            PoseSteering(turn);
            if(!_steeringWheel.Basis.Y.IsEqualApprox(axle) || (_steeringWheel.Basis*Vector3.Forward).X*turn>=0 ||
                _steerNeedle.Basis.Y.X*turn>=0)
                throw new Exception("Steering rim and needle must follow the turn without tilting the column");
        }
        PoseSteering(Bus.Steering);
        var body=Bus.Model.FindChildren("bus_Body*","MeshInstance3D",true,false).Cast<MeshInstance3D>().Single();
        if(!Enumerable.Range(0,body.Mesh.GetSurfaceCount()).Any(i=>body.GetSurfaceOverrideMaterial(i) is
            StandardMaterial3D { Transparency:BaseMaterial3D.TransparencyEnum.Alpha }) ||
            !_vehicleMeshes.Any(m=>m.Mesh==_fittings["Saloon"]) || !_vehicleMeshes.Any(m=>m.Mesh==_fittings["Driver"]) ||
            _vehicleMeshes.Count(m=>Enumerable.Range(0,4).Any(index=>m.Mesh==_fittings["Rider"+index]))!=9 ||
            _sideBlinds.Count!=2)
            throw new Exception("Missing bus glazing, interior, occupants or side blinds");
        var wheels=Bus.Model.FindChildren("Wheel_*","Node3D",true,false).Cast<Node3D>().ToArray();
        var doors=Bus.Model.FindChildren("Door_*","Node3D",true,false).Cast<Node3D>().ToArray();
        if(wheels.Length!=6 || doors.Length!=4 || doors.Any(door=>door.GetNode<MeshInstance3D>("DoorTrim").Mesh!=_fittings["DoorTrim"]))
            throw new Exception("Missing animated opening or axle trim");
        var travel=Bus.DoorSweep().ToArray();
        foreach(var wheel in wheels)
        {
            var hub=wheel.GetNode<MeshInstance3D>("Hub");
            var center=wheel.Transform*hub.Position;
            if(!center.IsEqualApprox(wheel.Position+Vector3.Right*(Math.Sign(wheel.Position.X)*.159f)))
                throw new Exception($"Off-axis cap on {wheel.Name}");
            var bounds=wheel.Transform*hub.Transform*hub.GetAabb();
            if(travel.Any(panel=>panel.Intersects(bounds)))
                throw new Exception($"Sliding door intersects {wheel.Name} hub");
        }
        var atlas=(_fittings["Coachwork"].SurfaceGetMaterial(0) as StandardMaterial3D)?.AlbedoTexture;
        if(atlas==null || atlas.GetWidth()!=1024 || _vehicleMeshes.Count(m=>m.Mesh==_fittings["Needle"])!=2)
            throw new Exception("Missing fleet texture or cab instruments");
        var batches=GetNode("StreetFittings").GetChildren().Cast<MultiMeshInstance3D>().ToArray();
        foreach(var part in new[]{"WallRun","WallLight","ServiceBox","CrossBeam","RoadStud","DeckJoint","DeckDrain","Jade","Coral","Condenser"})
        {
            uint layer=part is "WallRun" or "WallLight" or "ServiceBox" or "CrossBeam"?2u:1u;
            var groups=batches.Where(b=>b.Multimesh.Mesh==_fittings[part]).ToArray();
            if(groups.Length==0 || groups.Any(g=>g.Layers!=layer || g.Multimesh.InstanceCount==0))
                throw new Exception($"Missing or incorrectly lit {part} batch");
        }
        if(_fittings["CrossBeam"].GetAabb().Position.Y<5.25f)
            throw new Exception("Ceiling fittings intrude into tunnel clearance");
        GD.Print($"ANTILA_FITTINGS_OK: six hubs, four clear door sweeps, cab gauges, atlas and {batches.Length} scenery batches");
    }
}
