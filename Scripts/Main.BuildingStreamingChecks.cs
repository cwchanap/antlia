using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    private async void RunBuildingLoaderCheck()
    {
        try{await CheckBuildingLoaderRecovery();QuitGame();}
        catch(Exception error){GD.PushError("ANTILA_SELF_TEST_FAILED: "+error);QuitGame(1);}
    }

    private async Task CheckBuildingLoaderRecovery()
    {
        string path="res://evidence/building-streaming-loader-fixture.tscn";
        string absolute=ProjectSettings.GlobalizePath(path);
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(absolute)!);
        var fixture=new BuildingChunk {Id="loader-recovery",Path=path,Bounds=new Rect2(100000,100000,1,1)};
        bool printErrors=Engine.PrintErrorMessages;
        try
        {
            // The missing-file error is deliberate; restore normal diagnostics before reporting any assertion failure.
            Engine.PrintErrorMessages=false;
            if(System.IO.File.Exists(absolute))System.IO.File.Delete(absolute);
            fixture.Pending=LoadInBackground<PackedScene>(path);
            for(int i=0;i<600 && !fixture.Pending.IsCompleted;i++)
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(!fixture.Pending.IsCompleted)throw new Exception("Missing building fixture did not finish");
            bool failed=false;
            try{FinishBuildingRequest(fixture,Vector3.Zero);}catch(Exception){failed=true;}
            if(!failed || fixture.Pending!=null || ResourceLoader.HasCached(path))
                throw new Exception("Failed building request retained its resource or pending task");
            System.IO.File.WriteAllText(absolute,"[gd_scene format=3]\n\n[node name=\"LoaderFixture\" type=\"Node3D\"]\n");
            // The fixture is outside the keep radius. Each successful load
            // must disappear from the cache as soon as we discard the result.
            for(int i=0;i<32;i++)
            {
                fixture.Pending=LoadInBackground<PackedScene>(path);
                FinishBuildingRequest(fixture,Vector3.Zero);
                if(fixture.Pending!=null || ResourceLoader.HasCached(path))
                    throw new Exception("Discarded building fixture stayed in the loader cache");
            }
        }
        finally
        {
            TakeLoad(ref fixture.Pending)?.Dispose();
            Engine.PrintErrorMessages=printErrors;
            if(System.IO.File.Exists(absolute))System.IO.File.Delete(absolute);
        }
        GD.Print("ANTILA_BUILDING_LOADER_RECOVERY_OK: failed task drained; repaired asset loads on retry, 32 discarded loads released");
    }

    private static void CheckHarbourPixels(Image reference,byte[] data,ImageTexture coarse,
        Godot.Collections.Dictionary<Vector2I,Variant> tiles,GDScript codec)
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        // Check each interior row and both gutters, including partial edge tiles.
        int rows=PageCount(reference.GetHeight());
        for(int level=0;level<2;level++)
        {
            int width=reference.GetWidth()>>level,height=reference.GetHeight()>>level;
            for(int row=0;row<PageCount(height);row++)
            for(int column=0;column<PageCount(width);column++)
            {
                var key=new Vector2I(column,row+level*rows);
                using var decoded=UnpackHarbourTile(codec,tiles,key);
                var page=decoded.GetData();
                Check(page.Length==PageBytes,$"Harbour tile {key} has unexpected size");
                int left=column*PageSize-1,top=row*PageSize-1;
                int first=Math.Max(0,left),length=Math.Min(width,left+PageEdge)-first;
                for(int j=0;j<PageEdge;j++)
                {
                    int y=Math.Clamp(top+j,0,height-1);
                    int from=(int)reference.GetMipmapOffset(level)+2*(width*y+first);
                    if(!data.AsSpan(from,length*2).SequenceEqual(page.AsSpan(2*(PageEdge*j+first-left),length*2)))
                        throw new Exception($"Harbour tile {key} differs at row {j}");
                }
            }
        }
        using var tail=coarse.GetImage();
        Check(data.AsSpan((int)reference.GetMipmapOffset(2)).SequenceEqual(tail.GetData()),"Distant harbour levels changed");
        GD.Print($"ANTILA_HARBOUR_PIXELS_OK: {tiles.Count} imported tiles, gutters and coarse levels match the source");
    }

    private void CheckPageStreaming(ImageTexture texture,Vector3 original)
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        using(var reference=texture.GetImage())
            CheckHarbourPixels(reference,reference.GetData(),_harbourTail!,_harbourTiles,_tileCodec);
        var initial=_residentTiles.ToArray();
        var approach=original-Vector3.Right*(PageSize*HarbourBounds.Size.X/_harbourPixels.X);
        UpdateHarbourPages(approach,false);
        Check(initial.Where((key,i)=>_residentTiles[i]!=key).Count()==2 && _tileUploads.Count>0,
            "Moving across a tile boundary must budget the entering strip");
        for(int i=0;i<PageSlots && _tileUploads.Count>0;i++)UpdateHarbourPages(approach,false);
        Check(_tileUploads.Count==0,"Stationary tile queue stalled");
        foreach(var key in _harbourTiles.Keys)
        {
            int slot=Mathf.RoundToInt(_pageTable.GetPixelv(key).R*255)-1;
            Check(slot==Array.IndexOf(_residentTiles,key),"Recycled tile left a stale lookup");
        }
        if(DisplayServer.GetName()!="headless")
        {
            using var lookup=_pageLookup!.GetImage();
            Check(lookup.GetData().SequenceEqual(_pageTable.GetData()),"Native harbour lookup does not match resident slots");
            for(int slot=0;slot<PageSlots;slot++)
            {
                if(_residentTiles[slot] is not Vector2I key)continue;
                using var page=_harbourPages.GetLayerData(slot);
                using var decoded=DecodeHarbourTile(key);
                Check(page.GetData().SequenceEqual(decoded.GetData()),$"Native harbour tile {key} is stale");
            }
        }
        // Move both rings far enough to replace every layer. A regression
        // to per-tile byte[] decoding adds more than 9 MiB to a single jump.
        UpdateHarbourPages(original+Vector3.Forward*7000,true);
        Check(initial.All(key=>key==null || !Array.Exists(_residentTiles,other=>other==key)),
            "Harbour allocation probe did not replace the whole window");
        long before=GC.GetAllocatedBytesForCurrentThread();
        UpdateHarbourPages(original,true);
        long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
        Check(allocated<512*1024,$"Harbour tile refresh allocated {allocated} managed bytes");
        Check(initial.SequenceEqual(_residentTiles),"Harbour page return did not restore the starting window");
        GD.Print($"ANTILA_HARBOUR_PAGES_OK: {_harbourTiles.Count} tiles and gutters, mip tail, two uploads per frame and slot reuse, {allocated} managed bytes per full refresh");
    }

    private int CheckDriveRoadWindow()
    {
        if(_roads.Surveying || _buildingStreamingCheck)
            throw new Exception("Physical drive started with automatic road streaming disabled");
        int live=0;
        var position=Bus.GlobalPosition;
        foreach(var cell in _roads.Cells)
        {
            if(cell.Live!=null)live++;
            else if(BuildingDistanceSquared(cell.Bounds,position)<=cell.Range*cell.Range)
                throw new Exception($"Road collision {cell.Parent.Name} missing near the bus at {position}");
        }
        if(live==_roads.Cells.Count)throw new Exception("Physical drive retained the entire road survey");
        return live;
    }

    private async Task CheckWorldStreaming(Vector3 original)
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        if(_terrainMaskMode==TerrainMaskMode.Runtime)
        {
            using var district=LoadTerrainMask("surface_mask",Map.Bounds);
            using var dense=district.GetImage();
            CheckTerrainTilePixels(dense,_districtMask!,_districtTiles!,TerrainTileLayout.District);
        }
        if(_harbourTail!=null) // The full bake check uses the canonical dense image.
        {
            using var texture=LoadHarbourRg8(HarbourBounds);
            CheckPageStreaming(texture,original);
            if(DisplayServer.GetName()!="headless")await CheckTerrainFiltering(texture,original);
        }
        Check(StreamLead(Basis.Identity,20)==Vector3.Forward*96 && StreamLead(Basis.Identity,-4)==Vector3.Back*24,
            "Streaming lead must follow forward and reverse travel");
        int bridgeBodies=0;
        var target=new Vector3(549.97f,7,1662.43f);
        // Approach and leave the same deck without ResetAt's synchronous
        // preload. Exercise the normal distance gates and the queued work.
        void MoveRoadWindow(Vector3 from,Vector3 to)
        {
            var lead=from.DirectionTo(to)*96;
            int steps=Mathf.CeilToInt(from.DistanceTo(to)/16);
            for(int step=1;step<=steps;step++)
            {
                var at=from.Lerp(to,(float)step/steps);
                _roads.Update(at,at+lead,false);
                if(_roads.Cells.Any(c=>c.Live==null && BuildingDistanceSquared(c.Bounds,at)<=c.Range*c.Range))
                    throw new Exception($"Late road collision during approach at {at}");
            }
            _roads.Update(to,to,false);
            for(int i=0;i<_roads.Cells.Count && _roads.Busy;i++)_roads.Update(to,to,false);
            Check(!_roads.Busy,"Stationary road streaming stalled");
        }
        for(int pass=0;pass<3;pass++)
        {
            if(pass==0)MoveRoadWindow(original,target);
            else Bus.ResetAt(target,0);
            bridgeBodies=_roads.Cells.Count(c=>c.Live!=null);
            Check(bridgeBodies>0 && bridgeBodies<_roads.Cells.Count,"Expected a local road collision window at the bridge");
            await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
            using var ray=PhysicsRayQueryParameters3D.Create(target+Vector3.Up*7,target-Vector3.Up*1.5f,1);
            using var hit=GetWorld3D().DirectSpaceState.IntersectRay(ray);
            Check(hit.Count>0 && Mathf.Abs(hit["position"].AsVector3().Y-target.Y)<.1f,"Streamed bridge has no collision");
            var retired=hit["collider"].As<Node>();
            Check(_roads.Cells.Any(c=>c.Live==retired),"Bridge probe missed the streamed body");
            if(pass==0)MoveRoadWindow(target,original);
            else Bus.ResetAt(original,Map.Heading(22));
            Check(!GodotObject.IsInstanceValid(retired),"Distant bridge collision remained resident");
        }
        // Start from a settled window at the bus, independent of any camera
        // updates between physics frames. Only the lead can request new cells.
        _visuals.Update(original,original,true);
        var ahead=original+StreamLead(Basis.Identity,20);
        var expected=_visuals.Cells.Where(c=>c.Live==null &&
            BuildingDistanceSquared(c.Bounds,ahead)<=(c.Range+64)*(c.Range+64)).ToArray();
        _visuals.Update(original,ahead,false);
        int loaded=expected.Count(c=>c.Live!=null);
        Check(expected.Length>4 && loaded==4,$"Expected four visual prefetches, loaded {loaded} of {expected.Length}");
        for(int i=0;i<_visuals.Cells.Count && _visuals.Busy;i++)_visuals.Update(original,ahead,false);
        Check(!_visuals.Busy && expected.All(c=>c.Live!=null),"Stationary visual prefetch stalled");
        _visuals.Update(original,original,true);
        GD.Print($"ANTILA_WORLD_STREAMING_OK: {bridgeBodies}/{_roads.Cells.Count} road bodies near the bridge, bridge collision and eviction on two jumps and a gradual approach, {expected.Length} predicted visual cells");
    }

    private async Task CheckBuildingStreaming()
    {
        await CheckBuildingLoaderRecovery();
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        bool headless=DisplayServer.GetName()=="headless";
        bool NearbyMissing(Vector3 position)=>_buildingChunks.Any(c=>c.Instance==null && BuildingDistanceSquared(c.Bounds,position)<=BuildingLoadRadius*BuildingLoadRadius);
        int detailed=_city.FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>().Count(m=>m.Name.ToString().StartsWith("District"));
        if(detailed>=500)throw new Exception($"Building streaming eagerly retained {detailed} detailed chunks at H1");
        Check(_buildingChunks.Count>=3170 && detailed>50,"Streaming manifest or starting building window missing");
        Check(BuildingDistanceSquared(new Rect2(-128,-128,256,256),new Vector3(-128,0,128))==0 &&
            BuildingDistanceSquared(new Rect2(-128,-128,256,256),new Vector3(-131,0,132))==25,
            "Chunk selection must use conservative mesh bounds at negative cell edges");
        var original=Bus.Position;bool physics=Bus.IsPhysicsProcessing();Bus.SetPaused(true);_buildingStreamingCheck=true;
        int peak=0,teleports=0;
        int obstacles=_footpathObstacles.Count,placements=_sceneryCells.Values.Sum(cell=>cell.Props.Count);
        Check(placements>=_recreationProps.Count+_eastRecreationProps.Count,"Missing park scenery placements");
        void Window(Vector3 position)
        {
            Check(_buildingChunks.All(c=>BuildingDistanceSquared(c.Bounds,position)>BuildingLoadRadius*BuildingLoadRadius || c.Instance!=null),"Nearby building chunk missing after destination preparation");
            Check(_buildingChunks.All(c=>c.Instance==null || BuildingDistanceSquared(c.Bounds,position)<=BuildingKeepRadius*BuildingKeepRadius),"Distant detail was not evicted");
            Check(_buildingChunks.All(c=>c.Proxy.Visible==(c.Instance==null)),"Building detail/proxy handoff left a hole or duplicate");
            Check(!headless || !_buildingChunks.Any(c=>c.Pending!=null),"Headless streaming must not create mesh resources on loader threads");
            Check(_buildingVertices==_buildingChunks.Where(c=>c.Instance!=null).Sum(c=>c.Vertices) &&
                (_buildingVertices<=BuildingVertexBudget || _buildingChunks.All(c=>c.Instance==null ||
                BuildingDistanceSquared(c.Bounds,position)<=BuildingLoadRadius*BuildingLoadRadius)),"Building cache exceeded its optional geometry budget");
            Check(_roads.Cells.All(c=>c.Live==null ? BuildingDistanceSquared(c.Bounds,position)>c.Range*c.Range :
                BuildingDistanceSquared(c.Bounds,position)<=(c.Range+128)*(c.Range+128)),"Road collision window has a hole or stale body");
            Check(obstacles==_footpathObstacles.Count,"Streaming changed pedestrian clearance");
            foreach(var cell in _sceneryCells.Values)
            {
                float distance=BuildingDistanceSquared(cell.Bounds,position);
                int keep=cell.Range+160;
                if(cell.Live==null)
                    Check(distance>cell.Range*cell.Range,"Visible scenery was not prepared");
                else
                    Check(distance<=keep*keep && cell.Live.IsInsideTree() && cell.Live.GetChildCount()==cell.Props.Count,
                        "Stale or incomplete scenery cell");
            }
            int count=_buildingChunks.Count(c=>c.Instance!=null);peak=Math.Max(peak,count);
            Check(count<1000,"Streaming retained too much of the detailed city");
        }
        try
        {
            await CheckWorldStreaming(original);
            var retired=_buildingChunks.First(c=>c.Instance!=null);
            var oldScenery=_sceneryCells.Values.First(cell=>cell.Live!=null).Live!;
            var oldModel=retired.Instance!;var oldMesh=retired.Resources.OfType<Mesh>().First();
            var destinations=new List<Vector3>{_harbourRoutes[10].Points[^1],_harbourRoutes[13].Points[^1]};
            if(HasKaiTakDrive)destinations.Add(KaiTakDriveStart);
            destinations.Add(Routes[2].Path.At(Routes[2].Start,Routes[2].LaneAt(Routes[2].Start)));
            destinations.Add(original);
            foreach(var destination in destinations)
            {
                Bus.ResetAt(destination,0);Window(destination);
                if(teleports==0)Check(!GodotObject.IsInstanceValid(oldScenery),"Old scenery survived a distant teleport");
                await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
                var lot=_lots.Where(l=>new Vector2(l.Center.X-destination.X,l.Center.Z-destination.Z).Length()<700).First(l=>l.Height>12);
                using var ray=PhysicsRayQueryParameters3D.Create(lot.Center+Vector3.Up*(lot.Height+2),lot.Center+Vector3.Up*(lot.Height-1),1);
                Check(GetWorld3D().DirectSpaceState.IntersectRay(ray).Count>0,"Teleport destination has no real building roof collision");
                if(teleports++==0)Check(!GodotObject.IsInstanceValid(oldModel) && oldMesh.NativeInstance==IntPtr.Zero,"Eviction retained old building nodes or managed mesh ownership");
                GD.Print($"ANTILA_STREAMING_WINDOW: {destination}; {_buildingChunks.Count(c=>c.Instance!=null)} detail chunks");
            }
            GD.Print($"ANTILA_SCENERY_STREAMING_OK: {_sceneryCells.Values.Where(c=>c.Live!=null).Sum(c=>c.Props.Count)}/{placements} props at H1, stable clearance, eviction and return");
            // Approach a real chunk boundary through the runtime streaming path.
            var next=_buildingChunks.Where(c=>c.Instance==null).OrderBy(c=>BuildingDistanceSquared(c.Bounds,original)).First();
            var center=new Vector3(next.Bounds.GetCenter().X,0,next.Bounds.GetCenter().Y);
            var approach=original+(center-original).Normalized()*200;
            int beforeApproach=_buildingChunks.Count(c=>c.Instance!=null);
            Bus.Position=approach;_buildingStreamingCheck=false;UpdateWorldPhysics();_buildingStreamingCheck=true;
            int background=0;
            if(headless)
            {
                Check(!_buildingChunks.Any(c=>c.Pending!=null),"Headless streaming issued a threaded chunk request");
                Check(_buildingChunks.Count(c=>c.Instance!=null)>beforeApproach,"Headless streaming did not load approaching detail synchronously");
                Check(NearbyMissing(approach),"Headless stationary prefetch check needs more approaching detail chunks");
                int previous=_buildingChunks.Count(c=>c.Instance!=null);
                for(int frame=0;frame<3 && NearbyMissing(approach);frame++)
                {
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    _buildingStreamingCheck=false;UpdateWorldPhysics();_buildingStreamingCheck=true;
                    int current=_buildingChunks.Count(c=>c.Instance!=null);
                    Check(current>previous && !_buildingChunks.Any(c=>c.Pending!=null),"Headless stationary focus stopped synchronous chunk loading");
                    previous=current;
                }
            }
            else
            {
                Check(_buildingChunks.Any(c=>c.Pending!=null),"Approaching a new chunk did not request background loading");
                for(int frame=0;frame<600 && next.Instance==null;frame++)
                {
                    _buildingStreamingCheck=false;UpdateWorldPhysics();_buildingStreamingCheck=true;
                    background=Math.Max(background,_buildingChunks.Count(c=>c.Instance!=null));
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                }
                Check(next.Instance!=null && background>0,"Background chunk did not become detailed before reaching the bus");
            }
            // Leave outstanding requests behind, then immediately return: stale jobs must be drained and discarded.
            Bus.ResetAt(_harbourRoutes[10].Points[^1],0);Window(Bus.Position);Bus.ResetAt(original,Map.Heading(22));Window(original);
            Check(!_buildingChunks.Any(c=>c.Pending!=null),"Teleport retained obsolete background requests");
            GD.Print($"ANTILA_BUILDING_STREAMING_OK: {detailed}/{_buildingChunks.Count} initial detail chunks; peak {peak}; {teleports+2} teleports, real roof collision, {(headless?"main-thread":"background")} approach, eviction and return");
        }
        finally
        {
            Bus.ResetAt(original,Map.Heading(22));_buildingStreamingCheck=false;Bus.SetPaused(!physics);
        }
    }
}
