using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    private sealed class ChingDeckScenerySpan
    {
        private const float SlabDepth=.65f,BusHeight=4.2f;
        public Rect2 Bounds {get;}
        private readonly Vector3 _from,_axis,_right;
        private readonly float _slope,_low,_high;
        private readonly Plane[] _planes;

        public ChingDeckScenerySpan(Vector3 from,Vector3 to,float halfWidth)
        {
            _from=from;
            var delta=to-from;
            var horizontal=new Vector3(delta.X,0,delta.Z);
            float length=horizontal.Length();
            _axis=horizontal/length;_right=_axis.Cross(Vector3.Up);_slope=delta.Y/length;
            _low=Mathf.Min(from.Y,to.Y)-SlabDepth;_high=Mathf.Max(from.Y,to.Y)+BusHeight;
            // The modeled ramp sides flare out below the first 65 cm of rise.
            float width=halfWidth+Mathf.Clamp(-_low/SlabDepth,0,1);
            Bounds=new Rect2(new(from.X,from.Z),Vector2.Zero).Expand(new(to.X,to.Z)).Grow(width);
            _planes=new Plane[]{new(Vector3.Left,0),new(Vector3.Right,length),new(Vector3.Down,SlabDepth),
                new(Vector3.Up,BusHeight),new(Vector3.Forward,width),new(Vector3.Back,width)};
        }

        public bool Intersects(Mesh mesh,Transform3D transform)
        {
            var bounds=transform*mesh.GetAabb();
            if(bounds.End.Y<_low || bounds.Position.Y>_high ||
                !Bounds.Intersects(new Rect2(new(bounds.Position.X,bounds.Position.Z),new(bounds.Size.X,bounds.Size.Z))))
                return false;
            var faces=mesh.GetFaces();
            for(int i=0;i<faces.Length;i++)
            {
                var at=transform*faces[i]-_from;
                float along=at.Dot(_axis);
                faces[i]=new(along,at.Y-along*_slope,at.Dot(_right));
            }
            // Clip each visible face to the sloping slab and the driving space above it.
            for(int i=0;i<faces.Length;i+=3)
            {
                var part=Geometry3D.ClipPolygon(faces.AsSpan(i,3),_planes[0]);
                for(int p=1;p<_planes.Length && part.Length>=3;p++)part=Geometry3D.ClipPolygon(part,_planes[p]);
                if(part.Length>=3)return true;
            }
            return false;
        }
    }

    private static bool ChingLampNameBoard(LampPart part)=>Mathf.IsEqualApprox(part.Offset.Y,5.4f);

    private void CheckSharedBoxMeshes()
    {
        var root=new Node3D();AddChild(root);
        try
        {
            var size=new Vector3(1.25f,2.5f,3.75f);
            var a=Box(root,Vector3.Down*1000,size,"ff0000");
            var b=Box(root,Vector3.Down*1000,size,"0000ff");
            var c=Box(root,Vector3.Down*1000,size+Vector3.Up,"0000ff",true);
            if(a.Mesh.GetInstanceId()!=b.Mesh.GetInstanceId() || a.Mesh.GetInstanceId()==c.Mesh.GetInstanceId() ||
                a.MaterialOverride.GetInstanceId()==b.MaterialOverride.GetInstanceId() ||
                ((BoxMesh)c.Mesh).Size!=size+Vector3.Up ||
                ((BoxShape3D)root.FindChildren("*","CollisionShape3D",true,false).Cast<CollisionShape3D>().Single().Shape).Size!=size+Vector3.Up)
                throw new Exception("Equal-size boxes must share render geometry while retaining instance materials and collision dimensions");
        }
        finally{root.Free();}
        GD.Print("ANTILA_SHARED_BOX_MESHES_OK: shared geometry, independent materials and collision sizes");
    }

    // PROVISIONAL, remove with the temporary CI steps: prints what was built beside the pins asserted below (the sites
    // are repeated there). SceneryStopReservations holds the scenery, so moving a service stop must not move them.
    private void PrintSceneryPins()
    {
        GD.Print($"ANTILA_SCENERY_PIN counts (trees, lamps, people, kiosks): retained {_harbourSceneryBeforeLocal??_harbourSceneryCounts}; final {_harbourSceneryCounts}");
        foreach(var (name,site) in new[]{("LAI PO ROAD",new Vector3(-2873.641f,0,-3922.8013f)),("LUNG CHEUNG ROAD",new(27.2966f,0,-5341.782f)),("KAI LAI ROAD",new(3529.1677f,0,-3607.3215f))})
            GD.Print($"ANTILA_SCENERY_PIN {name}: pinned {site}; nearest boards "+string.Join("; ",GetChildren().OfType<Node3D>()
                .Where(node=>node.GetChildren().OfType<Label3D>().Any(label=>label.Text==name))
                .OrderBy(node=>node.Position.DistanceSquaredTo(site)).Take(3).Select(node=>$"{node.Position} travel {-node.Basis.Z}")));
        var grove=new Vector3(1748.0592f,0,1149.8582f);
        GD.Print($"ANTILA_SCENERY_PIN grove: pinned {grove}; nearest "+string.Join("; ",_islandDetails.Where(detail=>detail.Radius==3)
            .OrderBy(detail=>detail.Position.DistanceSquaredTo(grove)).Take(3).Select(detail=>detail.Position.ToString())));
    }

    private void CheckHarbourSceneryFiltering()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        var lotBounds=new[]{new Rect2(new(-140,-140),new(30,30)),new Rect2(new(250,250),new(8,8)),new Rect2(new(-2,126),new(5,5))};
        var lots=new Dictionary<long,List<int>>();
        for(int i=0;i<lotBounds.Length;i++)AddHarbourSceneryBounds(lots,lotBounds[i].Grow(3),i);
        foreach(var (p,margin) in new[]{(new Vector2(-128,-128),.6f),(new Vector2(-.01f,-.01f),0f),(new Vector2(128,128),1f),(new Vector2(-128.1f,-127.9f),3f),(new Vector2(1,128),3f)})
        {
            bool expected=false,actual=false;int previous=-1;
            lots.TryGetValue(HarbourSceneryCellKey(p),out var candidates);
            if(candidates!=null)foreach(int id in candidates)
            {
                Check(id>previous,"Harbour scenery cell candidates must keep source ordering");previous=id;
                if(lotBounds[id].Grow(margin).HasPoint(p))actual=true;
            }
            foreach(var bounds in lotBounds)if(bounds.Grow(margin).HasPoint(p))expected=true;
            Check(expected==actual,"Harbour lot bounds index must retain negative-coordinate and cell-edge matches");
            Check(candidates==null || candidates.Count<lotBounds.Length,"Harbour lot bounds query must filter distant fixtures");
        }
        Check(HarbourSceneryCellKey(new Vector2(-.01f,0))!=HarbourSceneryCellKey(new Vector2(0,0)) &&
            HarbourSceneryCellKey(new Vector2(-128,0))!=HarbourSceneryCellKey(new Vector2(-128.01f,0)),
            "Harbour scenery grid must floor negative coordinates at exact cell edges");

        var roads=new[]{(new Vector2(-260,-128),new Vector2(-100,-128)),(new Vector2(128,250),new Vector2(128,270)),(new Vector2(255,255),new Vector2(260,255))};
        var roadIndex=new Dictionary<long,List<int>>();
        for(int i=0;i<roads.Length;i++)AddHarbourSceneryBounds(roadIndex,new Rect2(roads[i].Item1,Vector2.Zero).Expand(roads[i].Item2).Grow(9),i);
        foreach(var (p,margin) in new[]{(new Vector2(-128,-120),3f),(new Vector2(128,244),1f),(new Vector2(247,255),3f),(new Vector2(0,0),.6f)})
        {
            bool expected=false,actual=false;
            foreach(var (a,b) in roads)if(p.DistanceTo(Geometry2D.GetClosestPointToSegment(p,a,b))<6+margin)expected=true;
            if(roadIndex.TryGetValue(HarbourSceneryCellKey(p),out var candidates))
                foreach(int id in candidates)if(p.DistanceTo(Geometry2D.GetClosestPointToSegment(p,roads[id].Item1,roads[id].Item2))<6+margin)actual=true;
            Check(expected==actual,"Harbour road bounds index must retain negative-coordinate and cell-edge clearance hits");
        }

        var details=new[]{(new Vector2(-128,-128),2.7f),(new Vector2(128,128),3f),(new Vector2(255,255),.3f)};
        var detailIndex=new Dictionary<long,List<int>>();
        for(int i=0;i<details.Length;i++)AddHarbourSceneryBounds(detailIndex,new Rect2(details[i].Item1,Vector2.Zero).Grow(details[i].Item2+4),i);
        foreach(var (p,margin) in new[]{(new Vector2(-122,-128),3f),(new Vector2(128,122),3f),(new Vector2(251,255),3f),(new Vector2(0,0),.6f)})
        {
            bool expected=false,actual=false;
            foreach(var (position,radius) in details)if(p.DistanceTo(position)<radius+margin+1)expected=true;
            if(detailIndex.TryGetValue(HarbourSceneryCellKey(p),out var candidates))
                foreach(int id in candidates)if(p.DistanceTo(details[id].Item1)<details[id].Item2+margin+1)actual=true;
            Check(expected==actual,"Harbour dynamic detail index must retain negative-coordinate and cell-edge collision hits");
        }
        PrintSceneryPins();
        // The survey road and park layout reserves space before roadside placement.
        var beaconIds=BeaconHillRoadIds;
        var expectedCounts=beaconIds.Length>0?(1553,5385,544,138):
            HasShamShuiPoWaterfrontStreets?(1554,5379,544,138):
            _kowloonAreaPhysicalPaths.Count>0?(1541,5362,544,138):
            _hasKowloonAreaTerrain?(1541,5365,544,138):
            HasKowloonArea?(1489,5238,544,138):HasKowloonInfill?(1431,5038,544,138):
            HasKwunTongTownCentre?(1404,4962,544,138):HasKwunTongStarter?(1390,4944,544,138):
            HasWongTaiSinConnections?(1362,4848,544,138):
            HasShamShuiPoWaterfront?(1362,4837,544,138):_hasShamShuiPoRecreation?(1345,4803,544,138):
            HasChoiHungDrive?(1355,4808,544,138):HasDiamondHillDrive?(1357,4794,544,138):
            HasKaiTakDrive?(1345,4739,544,138):(1268,4531,544,138);
        var retainedCounts=_harbourSceneryBeforeLocal??_harbourSceneryCounts;
        Check(retainedCounts==expectedCounts,
            $"Retained harbour scenery placement changed: {retainedCounts.Trees} trees, {retainedCounts.Lamps} lamps, {retainedCounts.People} pedestrians, {retainedCounts.Kiosks} kiosks");
        var parts=_lampChecks;
        foreach(var size in new[]{new Vector3(.12f,8.4f,.12f),new Vector3(1.9f,.10f,.10f),new Vector3(.55f,.12f,.35f)})
            Check(parts.Count(p=>p.Box.Size==size)==_harbourSceneryCounts.Lamps,"Missing street lamp parts of size "+size);
        void CheckStreetNameBoard(Vector3 site,string name,Vector3 travel)
        {
            var pole=GetChildren().OfType<Node3D>().Single(node=>node.Position.DistanceSquaredTo(site)<.001f &&
                node.GetChildren().OfType<Label3D>().Any(label=>label.Text==name));
            var center=pole.ToGlobal(new(0,5.4f,0));
            var board=parts.Single(p=>p.At.DistanceSquaredTo(center)<.001f).Box;
            var post=parts.Single(p=>p.At.DistanceSquaredTo(pole.ToGlobal(new(0,4.2f,0)))<.001f).Box;
            Check(board.Size.Z>post.Size.Z,$"The lamp post must not protrude through the {name} board at {site}");
            var labels=pole.GetChildren().OfType<Label3D>().Where(label=>label.Text==name && !label.DoubleSided && label.IsVisibleInTree()).ToArray();
            foreach(var viewer in new[]{-travel,travel})
                Check(labels.Any(label=>label.GlobalBasis.Z.Dot(viewer)>.99f &&
                    (label.GlobalPosition-center).Dot(viewer)>board.Size.Z/2),
                    $"The {name} nameplate must be readable on both faces of the board at {site}");
        }
        if(HasShamShuiPoWaterfrontStreets)
        {
            CheckStreetNameBoard(new(-2873.641f,0,-3922.8013f),"LAI PO ROAD",new(-.999662f,0,.026000f));
            var signSite=new Vector3(3529.1677f,0,-3607.3215f);
            Check(GetChildren().OfType<Node3D>().Any(node=>node.Position.DistanceSquaredTo(signSite)<.001f &&
                node.GetChildren().OfType<Label3D>().Any(label=>label.Text=="KAI LAI ROAD")),
                "Adding Sham Shui Po streets must preserve the existing Kai Lai Road sign in Kowloon Bay");
            var treeSite=new Vector3(1748.0592f,0,1149.8582f);
            Check(_islandDetails.Any(detail=>detail.Radius==3 && detail.Position.DistanceSquaredTo(treeSite)<.001f),
                "Adding Sham Shui Po streets must preserve the Hong Kong Island promenade grove");
            var waterfrontIds=ShamShuiPoWaterfrontArea.SourceIds;
            CheckRoadsideClearance(waterfrontIds);
            GD.Print($"ANTILA_SHAM_SHUI_PO_SCENERY_OK: {waterfrontIds.Length} waterfront streets clear of props, retained Kowloon Bay sign and Hong Kong Island grove");
        }
        if(beaconIds.Length>0)
        {
            CheckStreetNameBoard(new(27.2966f,0,-5341.782f),"LUNG CHEUNG ROAD",new(.825460f,0,.564460f));
            CheckRoadsideClearance(beaconIds);
            GD.Print($"ANTILA_BEACON_HILL_SCENERY_OK: {beaconIds.Length} streets clear of scenery at Lung Cheung Road and Lung Kui Road");
        }
        var localIds=ShamShuiPoLocalRoadIds;
        if(localIds.Length>0)
        {
            CheckRoadsideClearance(localIds);
            GD.Print($"ANTILA_SHAM_SHUI_PO_LOCAL_SCENERY_OK: {localIds.Length} new streets clear of scenery");
        }
        if(HasChingCheungDrive)
        {
            CheckRoadsideClearance(ChingCheungSceneryRoadIds.Where(id=>!_chingCheungModelDeckIds.Contains(id)).ToArray());
            var rampPlanter=new Vector3(-1303.9064f,0,-5244.939f);
            Check(_islandDetails.Any(detail=>detail.Radius==1 && detail.Position.DistanceSquaredTo(rampPlanter)<.001f),
                "Ching Cheung must preserve the planter below the Lung Cheung Road ramp");
            var deckLamp=new Vector3(-2554.2578f,0,-5024.433f);
            Check(parts.Any(p=>p.At.DistanceSquaredTo(deckLamp+Vector3.Up*4.2f)<.001f && Mathf.IsEqualApprox(p.Box.Size.Y,8.4f)) &&
                !parts.Any(p=>p.At.DistanceSquaredTo(deckLamp+Vector3.Up*5.4f)<.001f) &&
                !GetChildren().OfType<Node3D>().Any(node=>node.Position.DistanceSquaredTo(deckLamp)<.001f &&
                    node.GetChildren().OfType<Label3D>().Any()),"Ching Cheung must clear the flyover nameboard and preserve its lamp");
            GD.Print("ANTILA_CHING_CHEUNG_SCENERY_OK: clear grade-level roads, retained under-ramp planter, and clear flyover nameboard");
        }
        GD.Print("ANTILA_HARBOUR_SCENERY_FILTER_OK: negative coordinates, cell edges, exact road/lot/detail matches and deterministic source ordering");
    }

    private void CheckRoadsideClearance(string[] ids)
    {
        foreach(string id in ids)
        {
            var road=HarbourRoads[_harbourRoadIndex[id]];
            var line=road.Points.Select(at=>new Vector2(at.X,at.Z)).ToArray();
            var bounds=new Rect2(line[0],Vector2.Zero);
            foreach(var at in line)bounds=bounds.Expand(at);
            foreach(var (position,radius) in _islandDetails)
            {
                var at=new Vector2(position.X,position.Z);
                float clearance=road.Width/2+radius;
                if(!bounds.Grow(clearance+.02f).HasPoint(at))continue;
                for(int i=1;i<line.Length;i++)
                    if(at.DistanceTo(Geometry2D.GetClosestPointToSegment(at,line[i-1],line[i]))+.02f<clearance)
                        throw new InvalidOperationException($"Roadside scenery at {position} obstructs the carriageway on {id}");
            }
        }
    }
}
