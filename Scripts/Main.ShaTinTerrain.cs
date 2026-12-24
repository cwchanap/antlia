using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

public partial class Main
{
    private const string ShaTinTerrainPath="res://Data/sha-tin-terrain.json";
    private const float ShaTinTerrainBinSize=100;
    private const int ShaTinDriveIndex=ChoiWanInfillIndex+1;
    private const string ShaTinDriveName="Lung Cheung Road → Tai Wai via Lion Rock Tunnel";
    private Vector2 _shaTinTerrainOrigin;
    private int _shaTinTerrainColumns,_shaTinTerrainRows;
    private float _shaTinTerrainStep;
    private float[] _shaTinSurvey=Array.Empty<float>(),_shaTinGround=Array.Empty<float>();
    public bool HasShaTinCountryside=>_shaTinGround.Length>0;
    public bool HasShaTinDrive=>HasHarbourDrive(ShaTinDriveIndex);
    private int RetainedHarbourRoadCount=>HarbourRoads.Count-_shaTinRoads.Count-_districtSpeeds.Count;

    private void LoadShaTinMap()
    {
        if(!FileAccess.FileExists(ShaTinTerrainPath))return;
        using var document=JsonDocument.Parse(FileAccess.GetFileAsBytes(ShaTinTerrainPath));
        var data=document.RootElement;
        ReadShaTinGrid(data);
        using var extension=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/sun-tin-wai.json"));
        var sunTinWai=extension.RootElement;
        LoadSunTinWai(sunTinWai);
        LoadShaTinRoads(sunTinWai.GetProperty("roads"));
        if(!HasShaTinRoads)return;
        if(_harbourRoutes.Count!=ShaTinDriveIndex || _harbourRouteSources.Count!=ShaTinDriveIndex)
            throw new Exception("The Sha Tin route must follow the retained free drives");
        _harbourRoutes.Add((ShaTinDriveName,SourcePath(_shaTinOutwardIds)));
        _harbourRouteSources.Add(_shaTinOutwardIds);
        _harbourRoutes.Add((SunTinWaiName,SourcePath(_sunTinWaiOut)));
        _harbourRouteSources.Add(_sunTinWaiOut);
        LoadShaTinDistrict();
    }

    private void ReadShaTinGrid(JsonElement data)
    {
        var origin=data.GetProperty("origin");
        _shaTinTerrainOrigin=new(origin[0].GetSingle(),origin[1].GetSingle());
        _shaTinTerrainColumns=data.GetProperty("columns").GetInt32();
        _shaTinTerrainRows=data.GetProperty("rows").GetInt32();
        _shaTinTerrainStep=data.GetProperty("step").GetSingle();
        _shaTinSurvey=data.GetProperty("heights").EnumerateArray().Select(height=>height.GetSingle()).ToArray();
        if(!_shaTinTerrainOrigin.IsFinite() || !float.IsFinite(_shaTinTerrainStep) || _shaTinTerrainStep<=0 ||
            _shaTinTerrainColumns<2 || _shaTinTerrainRows<2 || _shaTinSurvey.Length!=(long)_shaTinTerrainColumns*_shaTinTerrainRows ||
            _shaTinSurvey.Any(height=>!float.IsFinite(height) || height< -20 || height>1000))
            throw new Exception("Invalid Lands Department Sha Tin terrain grid");
    }

    private void BuildShaTinCountryside()
    {
        if(_shaTinSurvey.Length==0)return;
        // Defer the district grid and all models until the first drive. The
        // old north backdrop is now contiguous, playable, collidable terrain.
        using var district=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/sha-tin-district-scenery.json"));
        ReadShaTinGrid(district.RootElement);
        using var east=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/tseung-kwan-o-scenery.json"));
        ExtendDistrictSurvey(east.RootElement);
        LoadShaTinLandscape();
        if(HasShaTinRoads)BuildShaTinRoadMeshes();
        BuildShaTinTerrain();
        BuildDistrictRoads();
        BuildShaTinLandscape();
        BuildShaTinVegetation();
        if(!HasShaTinRoads)return;
        BuildTaiWaiArrival();
        using var extension=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/sun-tin-wai.json"));
        var sunTinWai=extension.RootElement;
        BuildSunTinWai(sunTinWai.GetProperty("buildings"),sunTinWai.GetProperty("trees"));
        BuildDistrictScenery(district.RootElement,"Sha Tin");
        BuildDistrictScenery(east.RootElement,"Tseung Kwan O");
        BuildTownFootbridges();
        BuildCrossBayLink();
    }

    private FreeDriveGuide BuildShaTinGuide()=>new("=",ShaTinDriveName,_harbourRoutes[ShaTinDriveIndex].Points.ToArray(),
        SourcePath(_shaTinReturnIds).ToArray(),"Lung Cheung Road","Tai Wai","Lung Cheung Road",CabTitle:"Tai Wai via Lion Rock");

    private IEnumerable<(Vector3 From,Vector3 To,float Width)> ShaTinRetainedConnectionSpans()
    {
        foreach(var id in _shaTinOutwardIds.Concat(_shaTinReturnIds).Select(id=>id.TrimStart('-')).Distinct())
        {
            int index=_harbourRoadIndex[id];
            if(index>=RetainedHarbourRoadCount)continue;
            var road=HarbourRoads[index];
            for(int i=1;i<road.Points.Count;i++)yield return (road.Points[i-1],road.Points[i],road.Width);
        }
    }

    private float ShaTinHeightAt(Vector2 at,float[] heights)
    {
        if(heights.Length==0)return float.NaN;
        var grid=(at-_shaTinTerrainOrigin)/_shaTinTerrainStep;
        if(grid.X<0 || grid.Y<0 || grid.X>_shaTinTerrainColumns-1 || grid.Y>_shaTinTerrainRows-1)return float.NaN;
        int x=Math.Min((int)grid.X,_shaTinTerrainColumns-2),z=Math.Min((int)grid.Y,_shaTinTerrainRows-2);
        int a=z*_shaTinTerrainColumns+x,c=a+_shaTinTerrainColumns;
        float u=grid.X-x,v=grid.Y-z;
        if(u+v<=1)return heights[a]+(heights[a+1]-heights[a])*u+(heights[c]-heights[a])*v;
        return heights[c+1]+(heights[c]-heights[c+1])*(1-u)+(heights[a+1]-heights[c+1])*(1-v);
    }

    private static float ShaTinModelHeight(float surveyHeight)=>Mathf.Max(0,surveyHeight-8)*.8f;
    private float ShaTinSurveyHeight(Vector2 at)=>ShaTinModelHeight(ShaTinHeightAt(at,_shaTinSurvey));
    private float ShaTinGroundHeight(Vector2 at)=>ShaTinHeightAt(at,_shaTinGround);
    private static float ShaTinFeather(float t){t=Mathf.Clamp(t,0,1);return t*t*(3-2*t);}
    private static Vector2I ShaTinTerrainBin(Vector2 at)=>new(Mathf.FloorToInt(at.X/ShaTinTerrainBinSize),Mathf.FloorToInt(at.Y/ShaTinTerrainBinSize));

    private static Dictionary<Vector2I,List<int>> ShaTinTerrainIndex(IReadOnlyList<(Vector3 From,Vector3 To,float Width)> spans,float padding)
    {
        var cells=new Dictionary<Vector2I,List<int>>();
        for(int i=0;i<spans.Count;i++)
        {
            var (from,to,width)=spans[i];
            var a=new Vector2(from.X,from.Z);var b=new Vector2(to.X,to.Z);
            var pad=Vector2.One*(width/2+padding);
            var first=ShaTinTerrainBin(a.Min(b)-pad);var last=ShaTinTerrainBin(a.Max(b)+pad);
            for(int z=first.Y;z<=last.Y;z++)for(int x=first.X;x<=last.X;x++)
            {
                var key=new Vector2I(x,z);
                if(!cells.TryGetValue(key,out var ids))cells[key]=ids=new();
                ids.Add(i);
            }
        }
        return cells;
    }

    // The southern seam follows the retained city and keeps the original east-side relief and lots clear.
    private static readonly (float X,float Z)[] ShaTinSouthernSeam={
        (-3456,-10100),(-2000,-7680),(-1600,-5975),(-250,-5975),(375,-6075),(820,-5680),(1020,-5780),
        (1220,-6240),(1540,-6225),(1850,-6440),(2350,-6800),(3500,-6840),(4800,-7140),(6000,-7140)};

    // North-west corners of the 32 m survey cells where the retained land falls short of the seam.
    // CEDD's mainland and local hydrography confirm these cells are dry, including the sliver at (2080,-6592).
    private static readonly HashSet<Vector2I> ShaTinDrySeamCells=new() {
        new(1856,-6432),new(1984,-6528),new(1984,-6496),new(2016,-6528),new(2016,-6496),
        new(2048,-6560),new(2048,-6528),new(2048,-6496),new(2080,-6592),
        new(2112,-6624),new(2144,-6624),new(2176,-6656),new(2176,-6624),new(2176,-6592),
    };

    private static float ShaTinSeamZ(float x)
    {
        for(int i=1;i<ShaTinSouthernSeam.Length;i++)
        {
            var (from,a)=ShaTinSouthernSeam[i-1];var (to,b)=ShaTinSouthernSeam[i];
            if(x<=to)return Mathf.Lerp(a,b,Mathf.Clamp((x-from)/(to-from),0,1));
        }
        return ShaTinSouthernSeam[^1].Z;
    }

    private Color ShaTinTerrainColor(Vector3 position,Vector3 normal)
    {
        var low=new Color(ShaTinCountryParkAt(new(position.X,position.Z))?"557549":"899166");
        var high=new Color("64734b");
        float mottle=(Mathf.Sin(position.X*.021f+Mathf.Sin(position.Z*.016f))*Mathf.Sin(position.Z*.025f)+1)*.5f;
        var soil=low.Lerp(high,ShaTinFeather(position.Y/275)).Lightened(mottle*.13f);
        return soil.Lerp(new Color("888273"),ShaTinFeather((.84f-normal.Y)/.44f));
    }

    private void BuildShaTinTerrain()
    {
        int columns=_shaTinTerrainColumns,rows=_shaTinTerrainRows;
        float step=_shaTinTerrainStep;
        var vertices=new Vector3[_shaTinSurvey.Length];
        var normals=new Vector3[vertices.Length];
        var colors=new Color[vertices.Length];
        var indices=new List<int>((columns-1)*(rows-1)*6);
        _shaTinGround=new float[vertices.Length];
        const float feather=58,underCity=-.16f;
        var retainedSpans=ShaTinRetainedConnectionSpans().ToArray();
        var spansToShape=_shaTinSurfaceSpans.Concat(_shaTinPortalSpans).Concat(retainedSpans).ToArray();
        var cells=ShaTinTerrainIndex(spansToShape,step+feather);

        float ShapeHeight(Vector2 at,float survey,float districtSurvey)
        {
            if(at.X>_shaTinLandscapeBounds.End.X && at.Y<_tseungKwanOBounds.Position.Y ||
               at.Y>_shaTinLandscapeBounds.End.Y && at.X<_tseungKwanOBounds.Position.X)return underCity;
            float blend=ShaTinFeather((ShaTinSeamZ(at.X)-at.Y)/175);
            // East of x=5888 there are no old streets to stay flat for. Keep the first
            // overlapping cell just below the retained flat ground at x=5910.
            blend=Mathf.Max(blend,ShaTinFeather((at.X-5888)/64));
            // Tate's Cairn keeps the district's heights: the eastern tile flattens them to meet the old streets.
            float tatesRidge=ShaTinFeather((at.X-4100)/500)*ShaTinFeather((-at.Y-6730)/190)*ShaTinFeather((districtSurvey-165)/120);
            float natural=Mathf.Max(Mathf.Lerp(underCity,Mathf.Max(.04f,survey),blend),
                Mathf.Lerp(underCity,Mathf.Max(.04f,districtSurvey),tatesRidge));
            // Water has its own clipped bed. Keep dry vertices interpolated
            // just above the waterline so the promenade follows the bank.
            if(ShaTinRiverAt(at))natural=ShaTinRiverSurfaceHeight+.04f;
            if(!cells.TryGetValue(ShaTinTerrainBin(at),out var spans))return natural;
            float nearest=float.PositiveInfinity,roadHeight=0,weight=0;
            foreach(int index in spans)
            {
                var (from,to,width)=spansToShape[index];
                var axis=new Vector2(to.X-from.X,to.Z-from.Z);
                float t=Mathf.Clamp((at-new Vector2(from.X,from.Z)).Dot(axis)/Mathf.Max(.001f,axis.LengthSquared()),0,1);
                float distance=at.DistanceTo(new Vector2(from.X,from.Z)+axis*t)-width/2;
                if(distance>=nearest || distance>step+feather)continue;
                nearest=distance;roadHeight=Mathf.Lerp(from.Y,to.Y,t)-.22f;
                weight=1-ShaTinFeather((distance-step)/feather);
            }
            return Mathf.Lerp(natural,roadHeight,weight);
        }

        for(int z=0;z<rows;z++)for(int x=0;x<columns;x++)
        {
            int i=z*columns+x;
            var at=_shaTinTerrainOrigin+new Vector2(x,z)*step;
            float height=ShapeHeight(at,ShaTinModelHeight(_shaTinSurvey[i]),ShaTinModelHeight(_districtOnlySurvey[i]));
            _shaTinGround[i]=height;
            vertices[i]=new(at.X,height,at.Y);
        }
        // Keep the complete 32 m cells under the new ribbons below the road
        // surface. Dropping intersecting triangles would open holes on bends.
        var buried=new List<(Vector3 From,Vector3 To,float Width)>();
        var cuts=new List<Vector2[]>();
        foreach(string id in _districtSpeeds.Keys)
        {
            var road=HarbourRoads[_harbourRoadIndex[id]];
            // Retain the park above the buried highway. At each portal trim
            // the ground inside the 25 cm thickness of the concrete walls.
            if(road.Tunnel && road.Points.All(p=>p.Y<0))
            {
                for(int i=1;i<road.Points.Count;i++)
                    buried.Add((road.Points[i-1],road.Points[i],road.Width));
                var outline=Geometry2D.OffsetPolyline(road.Points.Select(Plan).ToArray(),road.Width/2+.12f,
                    Geometry2D.PolyJoinType.Miter,Geometry2D.PolyEndType.Butt);
                cuts.Add(outline.Single());
                continue;
            }
            float margin=(road.Width/2+5)/step;
            foreach(var point in road.Points)
            {
                var grid=(new Vector2(point.X,point.Z)-_shaTinTerrainOrigin)/step;
                int x0=Math.Max(0,Mathf.FloorToInt(grid.X-margin)),x1=Math.Min(columns-1,Mathf.CeilToInt(grid.X+margin));
                int z0=Math.Max(0,Mathf.FloorToInt(grid.Y-margin)),z1=Math.Min(rows-1,Mathf.CeilToInt(grid.Y+margin));
                for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)
                {
                    int i=z*columns+x;
                    vertices[i].Y=_shaTinGround[i]=Mathf.Min(_shaTinGround[i],point.Y-.14f);
                }
            }
        }
        FitTatesCairnBuildingPads(vertices);

        for(int z=0;z<rows;z++)for(int x=0;x<columns;x++)
        {
            int i=z*columns+x;
            var across=vertices[z*columns+Math.Min(x+1,columns-1)]-vertices[z*columns+Math.Max(0,x-1)];
            var along=vertices[Math.Min(z+1,rows-1)*columns+x]-vertices[Math.Max(0,z-1)*columns+x];
            normals[i]=along.Cross(across).Normalized();
            colors[i]=ShaTinTerrainColor(vertices[i],normals[i]);
        }

        // Refine terrain where a coarse triangle would intrude into a bore, pavement, or raised approach.
        var clearSpans=buried.Concat(_shaTinTunnelSpans).Concat(_shaTinDeckSpans).Concat(_shaTinSurfaceSpans).Concat(retainedSpans).ToArray();
        var roadCells=ShaTinTerrainIndex(clearSpans,step*1.5f);
        var cookedVertices=vertices.ToList();var cookedNormals=normals.ToList();var cookedColors=colors.ToList();
        int openings=0;
        static Vector2 Plan(Vector3 p)=>new(p.X,p.Z);
        bool ConflictsWithRoad(Vector3 a,Vector3 b,Vector3 c,out bool trim)
        {
            trim=false;
            var center=(Plan(a)+Plan(b)+Plan(c))/3;
            if(!roadCells.TryGetValue(ShaTinTerrainBin(center),out var spans))return false;
            float low=Mathf.Min(a.Y,Mathf.Min(b.Y,c.Y)),high=Mathf.Max(a.Y,Mathf.Max(b.Y,c.Y));
            float radius=Mathf.Max(Plan(a).DistanceTo(center),Mathf.Max(Plan(b).DistanceTo(center),Plan(c).DistanceTo(center)));
            foreach(int span in spans)
            {
                var (from,to,width)=clearSpans[span];
                bool covered=span<buried.Count+_shaTinTunnelSpans.Count;
                if(high<Mathf.Min(from.Y,to.Y)-.1f || (covered && low>Mathf.Max(from.Y,to.Y)+ShaTinTunnelHeight+.3f))continue;
                var closest=Geometry2D.GetClosestPointToSegment(center,Plan(from),Plan(to));
                if(center.DistanceTo(closest)>=radius+width/2+.35f)continue;
                trim=span<buried.Count;
                return true;
            }
            return false;
        }
        int Midpoint(int a,int b)
        {
            int index=cookedVertices.Count;
            cookedVertices.Add((cookedVertices[a]+cookedVertices[b])/2);
            cookedNormals.Add((cookedNormals[a]+cookedNormals[b]).Normalized());
            cookedColors.Add(cookedColors[a].Lerp(cookedColors[b],.5f));
            return index;
        }
        void AddGroundFace(int a,int b,int c,bool trim=false)
        {
            var at=Plan(cookedVertices[a]);var next=Plan(cookedVertices[b]);var last=Plan(cookedVertices[c]);
            ShaTinWaterBody? water=null;
            Godot.Collections.Array<Vector2[]> dry;
            if(trim)
            {
                // Even a 4 m triangle can touch both bores. Work in the
                // triangle's local coordinates just as for the shoreline.
                dry=new(){new[]{Vector2.Zero,next-at,last-at}};
                foreach(var cut in cuts)
                {
                    var outline=cut.Select(p=>p-at).ToArray();
                    var parts=new Godot.Collections.Array<Vector2[]>();
                    foreach(var ring in dry)parts.AddRange(Geometry2D.ClipPolygons(ring,outline));
                    dry=parts;
                }
            }
            else if(!TryClipShaTinWaterTriangle(at,next,last,out water,out dry))
            {
                indices.Add(a);indices.Add(b);indices.Add(c);
                return;
            }
            var ab=next-at;var ac=last-at;
            float area=ab.Cross(ac);
            int Vertex(Vector3 position,Vector3 normal,Color color)
            {
                int index=cookedVertices.Count;
                cookedVertices.Add(position);cookedNormals.Add(normal);cookedColors.Add(color);
                return index;
            }
            int GroundVertex(Vector2 local)
            {
                float u=local.Cross(ac)/area,v=ab.Cross(local)/area,w=1-u-v;
                var position=cookedVertices[a]*w+cookedVertices[b]*u+cookedVertices[c]*v;
                var plan=at+local;
                // The coarse survey interpolation can undershoot the smaller reservoir's shore.
                if(water is {IsReservoir:true} && position.Y<water.SurfaceHeight && IsShaTinWaterBank(water,plan,plan))
                    position.Y=water.SurfaceHeight;
                else
                {
                    if(local==Vector2.Zero)return a;
                    if(local==ab)return b;
                    if(local==ac)return c;
                }
                var normal=(cookedNormals[a]*w+cookedNormals[b]*u+cookedNormals[c]*v).Normalized();
                var color=cookedColors[a]*w+cookedColors[b]*u+cookedColors[c]*v;
                return Vertex(new(plan.X,position.Y,plan.Y),normal,color);
            }
            foreach(var ring in dry)
            {
                var faces=Geometry2D.TriangulatePolygon(ring);
                if(faces.Length==0 || Geometry2D.IsPolygonClockwise(ring))
                    throw new InvalidOperationException($"Invalid ground fragment at {water?.NodeName??"tunnel"} near {at}");
                var points=ring.Select(GroundVertex).ToArray();
                for(int i=0;i<faces.Length;i+=3)
                {
                    indices.Add(points[faces[i]]);indices.Add(points[faces[i+1]]);indices.Add(points[faces[i+2]]);
                }
                if(water==null)continue;
                for(int i=0;i<points.Length;i++)
                {
                    var from=cookedVertices[points[i]];var to=cookedVertices[points[(i+1)%points.Length]];
                    var direction=Plan(to)-Plan(from);
                    bool upFrom=from.Y>water.BedHeight+.001f,upTo=to.Y>water.BedHeight+.001f;
                    if((!upFrom && !upTo) || direction.LengthSquared()<.000001f || !IsShaTinWaterBank(water,Plan(from),Plan(to)))continue;
                    var facing=new Vector3(direction.Y,0,-direction.X).Normalized();
                    var color=new Color("77705d");
                    int topA=Vertex(from,facing,color),topB=Vertex(to,facing,color);
                    int bedA=Vertex(new(from.X,water.BedHeight,from.Z),facing,color);
                    int bedB=Vertex(new(to.X,water.BedHeight,to.Z),facing,color);
                    if(upTo){indices.Add(topA);indices.Add(bedB);indices.Add(topB);}
                    if(upFrom){indices.Add(topA);indices.Add(bedA);indices.Add(bedB);}
                }
            }
        }
        void AddFace(int a,int b,int c,int depth)
        {
            if(!ConflictsWithRoad(cookedVertices[a],cookedVertices[b],cookedVertices[c],out bool trim))
            {
                AddGroundFace(a,b,c);
                return;
            }
            if(depth==0)
            {
                if(trim)AddGroundFace(a,b,c,true);
                else openings++;
                return;
            }
            int ab=Midpoint(a,b),bc=Midpoint(b,c),ca=Midpoint(c,a);
            AddFace(a,ab,ca,depth-1);AddFace(ab,b,bc,depth-1);
            AddFace(ca,bc,c,depth-1);AddFace(ab,bc,ca,depth-1);
        }
        for(int z=0;z<rows-1;z++)for(int x=0;x<columns-1;x++)
        {
            int a=z*columns+x,b=a+1,c=a+columns,d=c+1;
            bool underRetainedCity=vertices[a].Y==underCity && vertices[b].Y==underCity && vertices[c].Y==underCity && vertices[d].Y==underCity;
            if(underRetainedCity && !(step==32 && ShaTinDrySeamCells.Contains(new((int)vertices[a].X,(int)vertices[a].Z))))continue;
            AddFace(a,b,c,3);AddFace(b,d,c,3);
        }

        var arrays=new Godot.Collections.Array();arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex]=cookedVertices.ToArray();
        arrays[(int)Mesh.ArrayType.Normal]=cookedNormals.ToArray();
        arrays[(int)Mesh.ArrayType.Color]=cookedColors.ToArray();
        arrays[(int)Mesh.ArrayType.Index]=indices.ToArray();
        var mesh=new ArrayMesh();mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
        var material=new StandardMaterial3D {VertexColorUseAsAlbedo=true,Roughness=.96f,
            AlbedoTexture=GD.Load<Texture2D>("res://Assets/Textures/park-ground.png"),Uv1Triplanar=true,Uv1Scale=new(.17f,.17f,.17f)};
        var terrain=new MeshInstance3D {Name="ShaTinCountrysideGround",Mesh=mesh,MaterialOverride=material};
        AddChild(terrain);
        var body=new StaticBody3D {Name="TerrainSupport"};terrain.AddChild(body);
        body.AddChild(new CollisionShape3D {Shape=mesh.CreateTrimeshShape()});
        GD.Print($"ANTILA_SHA_TIN_TERRAIN: {columns}×{rows} LandsD survey samples, {indices.Count/3} ground faces, {openings} road-cut triangles, peak {_shaTinGround.Max():0.0} m");
    }

    private void CheckShaTinTerrain()
    {
        if(!HasShaTinCountryside || !HasShaTinDrive)throw new Exception("Sha Tin countryside and the Lion Rock Tunnel drive must be available");
        var space=GetWorld3D().DirectSpaceState;
        CheckShaTinRiver(space);
        CheckTaiWaiArrival();
        CheckShaTinReservoirs(space);
        foreach(var (at,min,max) in new[]{(new Vector2(1528.33f,-6454.70f),270f,410f),
                                         (new Vector2(4681.21f,-6983.21f),350f,465f),
                                         (new Vector2(898,-8500),0f,105f),(new Vector2(1558,-9720),0f,45f)})
        {
            float height=ShaTinGroundHeight(at);
            var expected=new Vector3(at.X,height,at.Y);
            using var ray=PhysicsRayQueryParameters3D.Create(expected+Vector3.Up*3,expected-Vector3.Up*3,1);
            var hit=space.IntersectRay(ray);
            if(!float.IsFinite(height) || height<min || height>max || hit.Count==0 ||
                MathF.Abs(hit["position"].AsVector3().Y-height)>.06f)
                throw new Exception($"Sha Tin terrain at {at} needs surveyed relief and mesh support, got {height:0.00} m");
        }
        foreach(var at in new[]{new Vector3(1867.17f,0,-6418.65f),new Vector3(2018.82f,0,-6519.76f),new Vector3(2156,0,-6622.52f)})
        {
            using var seam=PhysicsRayQueryParameters3D.Create(at+Vector3.Up,at-Vector3.Up,1);
            using var hit=space.IntersectRay(seam);
            if(hit.Count==0)throw new Exception($"The dry Sha Tin seam needs terrain support at {at}");
        }
        GD.Print("ANTILA_SHA_TIN_DRY_SEAM_OK: all three formerly open seam patches have ground support");
        foreach(var (from,to,width) in ShaTinRetainedConnectionSpans())
        foreach(float lane in BusEnvelopeOffsets(width,false))
        {
            var at=from.Lerp(to,.5f)+(to-from).Cross(Vector3.Up).Normalized()*lane;
            using var ray=PhysicsRayQueryParameters3D.Create(at+Vector3.Up*4.3f,at-Vector3.Up*.25f,1);
            using var hit=space.IntersectRay(ray);
            if(hit.Count==0 || Mathf.Abs(hit["position"].AsVector3().Y-at.Y)>.13f)
                throw new Exception($"Sha Tin terrain must leave the retained Lung Cheung Road lanes clear at {at}");
        }
        using var shortcut=new InputEventKey {Keycode=Key.Equal,PhysicalKeycode=Key.Equal,Pressed=true};
        ShowScreen(AppScreen.FreeDrive);_UnhandledInput(shortcut);
        if(Menu || !HarbourDrive || ActiveFreeDriveGuide is not {Shortcut:"=",Outward.Length:>1,Return.Length:>1} guide)
            throw new Exception("Physical '=' must start the signed Lion Rock Tunnel drive and guide");
        Hud.CheckFreeDriveGuideMap(guide);
        CheckShaTinSpeedLimits();
        GD.Print("ANTILA_SHA_TIN_TERRAIN_OK: Lion Rock, Tate's Cairn, Sha Tin lowland, solid surveyed ground and the physical '=' guide");
    }

    private async void CaptureShaTinCountryside()
    {
        try
        {
            if(!HasShaTinDrive || DisplayServer.GetName()=="headless")
                throw new Exception("Sha Tin review requires the Lion Rock drive and a rendered viewport");
            SelfTest=true;SetProcess(false);SetPhysicsProcess(false);SetProcessUnhandledInput(false);
            Bus.SetPaused(true);Bus.Model.Visible=false;Hud.Visible=false;
            Camera.Fov=61;Camera.Far=7700;
            var portal=SourcePath("-TD_107772");
            float entrance=portal.Zip(portal.Skip(1),(a,b)=>a.DistanceTo(b)).Sum();
            var from=GradeReviewPoint(portal,entrance-18)+Vector3.Up*2.55f;
            var aim=GradeReviewPoint(SourcePath("-TD_107937"),23)+Vector3.Up*2.2f;
            bool estate=OS.GetCmdlineUserArgs().Contains("--sun-tin-wai-review");
            var directory=ProjectSettings.GlobalizePath(estate?"res://evidence/sun-tin-wai":"res://evidence/sha-tin-countryside-2026-12-02");
            System.IO.Directory.CreateDirectory(directory);
            var shots=new (string Name,Vector3 From,Vector3 Target)[] {
                ("wong-tai-sin-ridge",new(2450,255,-5520),new(2570,210,-6960)),
                ("tates-cairn-landmarks",new(4560,488,-6855),new(4650,440,-6963)),
                ("sha-tin-valley",new(3130,290,-9680),new(1110,68,-8370)),
                ("lion-rock-south-portal",from,aim),
            };
            if(estate)
            {
                ShowScreen(AppScreen.FreeDrive);StartHarbourDrive(SunTinWaiIndex);
                SetCab(false);Bus.SetPaused(true);
                var terminus=new RoutePath();
                foreach(var point in SourcePath("TD_164234"))terminus.Add(point,0,"SUN TIN WAI");
                Bus.ResetAt(terminus.At(47,-3.8f),terminus.Heading(47));
                Bus.Position-=Vector3.Up*.09f;
                var bus=Bus.Position;
                shots=new (string,Vector3,Vector3)[]{
                    ("sun-tin-wai",bus+Bus.Basis*new Vector3(6.8f,3.6f,-14),bus+Bus.Basis*new Vector3(-1.65f,2,0)),
                    ("estate-loop",new(1660,127,-8182),new(1420,20,-8450)),
                    ("tai-wai-station",new(779,2.4f,-8690),new(804,2.6f,-8710)),
                    ("che-kung-miu-road",new(1105,3,-8823),new(1192,5,-8851)),
                    ("che-kung-temple",new(1100,11,-8805),new(1098,8,-8745)),
                    ("route-guide",bus+Vector3.Up*80+Vector3.Back*65,bus),
                };
            }
            foreach(var (name,position,target) in shots)
            {
                if(name=="route-guide")
                {
                    using var key=new InputEventKey {Keycode=Key.M,PhysicalKeycode=Key.M,Pressed=true};
                    _UnhandledInput(key);
                    Hud.Visible=true;Hud.QueueRedraw();
                }
                PrepareWorldAt(position);
                Camera.Position=position;Camera.LookAt(target);UpdateKowloonAreaCameraFog();
                for(int i=0;i<4;i++)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                RenderingServer.ForceDraw(false);
                using var image=GetViewport().GetTexture().GetImage();
                string output=System.IO.Path.Combine(directory,name+".png");
                if(image.IsEmpty() || image.SavePng(output)!=Error.Ok)throw new Exception("Could not save "+output);
            }
            GD.Print($"ANTILA_SHA_TIN_CAPTURE_OK: {shots.Length} native views");QuitGame();
        }
        catch(Exception error){GD.PushError("ANTILA_SHA_TIN_CAPTURE_FAILED: "+error);QuitGame(1);}
    }
}
