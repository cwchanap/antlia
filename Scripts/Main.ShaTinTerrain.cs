using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

public partial class Main
{
    private const string ShaTinTerrainPath="res://Data/sha-tin-terrain.json";
    private const string DistrictTerrainPath="res://Data/district-terrain.json";
    private const float ShaTinTerrainBinSize=100;
    // Baked height of the ground beneath the retained flat city.
    private const float DistrictUnderCity=-.16f;
    private const int ShaTinChunkCells=64;
    private const int ShaTinDriveIndex=ChoiWanInfillIndex+1;
    private const string ShaTinDriveName="Lung Cheung Road → Tai Wai via Lion Rock Tunnel";

    // Heights on a square lattice. Each cell splits from its north-east to its south-west corner.
    private sealed record HeightGrid(Vector2 Origin,float Step,int Columns,int Rows,float[] Heights)
    {
        public Rect2 Bounds=>new(Origin,new Vector2(Columns-1,Rows-1)*Step);

        public Vector2I Cell(Vector2 at)
        {
            var grid=(at-Origin)/Step;
            return new(Math.Min(Mathf.FloorToInt(grid.X),Columns-2),Math.Min(Mathf.FloorToInt(grid.Y),Rows-2));
        }

        public float HeightAt(Vector2 at)
        {
            var grid=(at-Origin)/Step;
            if(grid.X<0 || grid.Y<0 || grid.X>Columns-1 || grid.Y>Rows-1)return float.NaN;
            var cell=Cell(at);
            int a=cell.Y*Columns+cell.X,c=a+Columns;
            float u=grid.X-cell.X,v=grid.Y-cell.Y;
            if(u+v<=1)return Heights[a]+(Heights[a+1]-Heights[a])*u+(Heights[c]-Heights[a])*v;
            return Heights[c+1]+(Heights[c]-Heights[c+1])*(1-u)+(Heights[a+1]-Heights[c+1])*(1-v);
        }

        // A cell with all four corners under the city is left out of the ground.
        public bool Covers(int x,int z)
        {
            int a=z*Columns+x,c=a+Columns;
            return Mathf.Max(Mathf.Max(Heights[a],Heights[a+1]),Mathf.Max(Heights[c],Heights[c+1]))>DistrictUnderCity+.005f;
        }

        public static HeightGrid Read(string path,float unit)
        {
            using var document=JsonDocument.Parse(FileAccess.GetFileAsBytes(path));
            var data=document.RootElement;
            var origin=data.GetProperty("origin");
            var grid=new HeightGrid(new(origin[0].GetSingle(),origin[1].GetSingle()),data.GetProperty("step").GetSingle(),
                data.GetProperty("columns").GetInt32(),data.GetProperty("rows").GetInt32(),
                data.GetProperty("heights").EnumerateArray().Select(height=>height.GetSingle()*unit).ToArray());
            if(!grid.Origin.IsFinite() || !float.IsFinite(grid.Step) || grid.Step<=0 || grid.Columns<2 || grid.Rows<2 ||
                grid.Heights.Length!=(long)grid.Columns*grid.Rows || grid.Heights.Any(height=>!float.IsFinite(height) || height< -20 || height>1000))
                throw new InvalidOperationException("Invalid terrain grid "+path);
            return grid;
        }
    }

    // The selector profiles the original Lion Rock and Tai Wai roads on this survey.
    private HeightGrid? _lionRockSurvey;
    // The baked ground of the hilly districts, and a copy that the game seats under roads and buildings.
    private HeightGrid? _districtGround,_builtGround;
    private Vector2 _shaTinTerrainOrigin=>_builtGround!.Origin;
    private float _shaTinTerrainStep=>_builtGround!.Step;
    private int _shaTinTerrainColumns=>_builtGround!.Columns;
    private int _shaTinTerrainRows=>_builtGround!.Rows;
    private float[] _shaTinGround=>_builtGround!.Heights;
    public bool HasShaTinDrive=>HasHarbourDrive(ShaTinDriveIndex);
    private int RetainedHarbourRoadCount=>HarbourRoads.Count-_shaTinRoads.Count-_districtSpeeds.Count;
    // Every road but those of the Kowloon and Tsuen Wan districts, which are added last.
    private int RoadsBeforeKowloonCount=>_kowloonDistrictRoadStart<0?HarbourRoads.Count:_kowloonDistrictRoadStart;

    // The city joins need the district ground and water while the harbour is built.
    private void LoadDistrictGround()
    {
        if(_districtGround!=null)return;
        _districtGround=HeightGrid.Read(DistrictTerrainPath,.01f);
        _builtGround=_districtGround with {Heights=(float[])_districtGround.Heights.Clone()};
        IndexShaTinWater();
    }

    // True where the district ground is drawn.
    private bool DistrictGroundAt(Vector2 at)
    {
        var grid=_districtGround!;
        if(!float.IsFinite(grid.HeightAt(at)))return false;
        var cell=grid.Cell(at);
        return grid.Covers(cell.X,cell.Y);
    }

    private void LoadShaTinMap()
    {
        if(!FileAccess.FileExists(ShaTinTerrainPath))return;
        _lionRockSurvey=HeightGrid.Read(ShaTinTerrainPath,1);
        using var extension=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/sun-tin-wai.json"));
        var sunTinWai=extension.RootElement;
        LoadSunTinWai(sunTinWai);
        LoadShaTinRoads(sunTinWai.GetProperty("roads"));
        // The profile bake needs no more than these roads. The district is still laid against the old profiles.
        if(!HasShaTinRoads || OS.GetCmdlineUserArgs().Contains("--sha-tin-profiles-bake"))return;
        if(_harbourRoutes.Count!=ShaTinDriveIndex || _harbourRouteSources.Count!=ShaTinDriveIndex)
            throw new Exception("The Sha Tin route must follow the retained free drives");
        _harbourRoutes.Add((ShaTinDriveName,SourcePath(_shaTinOutwardIds)));
        _harbourRouteSources.Add(_shaTinOutwardIds);
        _harbourRoutes.Add((SunTinWaiName,SourcePath(_sunTinWaiOut)));
        _harbourRouteSources.Add(_sunTinWaiOut);
        LoadShaTinDistrict();
    }

    private void BuildShaTinCountryside()
    {
        if(_lionRockSurvey==null){BuildKowloonAreaWayfinding();return;}
        // Defer all models until the first drive.
        using var district=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/sha-tin-district-scenery.json"));
        using var east=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/sai-kung-scenery.json"));
        using var north=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/tai-po-scenery.json"));
        using var kowloon=JsonDocument.Parse(FileAccess.GetFileAsBytes($"res://Data/{KowloonDistricts}-scenery.json"));
        using var island=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/hong-kong-island-scenery.json"));
        using var tsuenWan=JsonDocument.Parse(FileAccess.GetFileAsBytes($"res://Data/{TsuenWanHills}-scenery.json"));
        using var tsuenWanTown=JsonDocument.Parse(FileAccess.GetFileAsBytes($"res://Data/{TsuenWanTown}-scenery.json"));
        using var tuenMun=JsonDocument.Parse(FileAccess.GetFileAsBytes($"res://Data/{TuenMun}-scenery.json"));
        LoadIslandStreetDetails(island.RootElement);
        LoadShaTinLandscape();
        if(HasShaTinRoads)BuildShaTinRoadMeshes();
        var cuts=BuildShaTinTerrain();
        BuildKowloonAreaWayfinding(); // before the street lights and trees, which keep out of the view of a sign
        BuildDistrictRoads();
        BuildShaTinLandscape();
        BuildShaTinVegetation();
        if(!HasShaTinRoads)return;
        BuildTaiWaiArrival();
        using var extension=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/sun-tin-wai.json"));
        var sunTinWai=extension.RootElement;
        BuildSunTinWai(sunTinWai.GetProperty("buildings"),sunTinWai.GetProperty("trees"));
        BuildDistrictScenery(district.RootElement,"Sha Tin",cuts);
        BuildDistrictScenery(east.RootElement,"Sai Kung",cuts);
        BuildDistrictScenery(island.RootElement,"Hong Kong Island",cuts);
        BuildDistrictScenery(north.RootElement,"Tai Po",cuts);
        BuildDistrictScenery(kowloon.RootElement,"Kowloon",cuts,flatCity:true);
        BuildDistrictScenery(tsuenWan.RootElement,"Tsuen Wan hills",cuts);
        BuildDistrictScenery(tsuenWanTown.RootElement,"Tsuen Wan town",cuts,flatCity:true);
        BuildDistrictScenery(tuenMun.RootElement,"Tuen Mun",cuts);
        BuildTownFootbridges();
        BuildCrossBayLink();
        BuildBigBridges();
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

    private static float ShaTinModelHeight(float surveyHeight)=>Mathf.Max(0,surveyHeight-8)*.8f;
    private float ShaTinSurveyHeight(Vector2 at)=>ShaTinModelHeight(_lionRockSurvey!.HeightAt(at));
    // A few district roads run on past the grid, over the flat city.
    private float ShaTinGroundHeight(Vector2 at)=>_builtGround?.HeightAt(at) is {} height?float.IsFinite(height)?height:0:float.NaN;
    private static float ShaTinFeather(float t){t=Mathf.Clamp(t,0,1);return t*t*(3-2*t);}
    private static Vector2I ShaTinTerrainBin(Vector2 at,float size=ShaTinTerrainBinSize)=>new(Mathf.FloorToInt(at.X/size),Mathf.FloorToInt(at.Y/size));

    private static Dictionary<Vector2I,List<int>> ShaTinTerrainIndex(IReadOnlyList<(Vector3 From,Vector3 To,float Width)> spans,float padding,float size=ShaTinTerrainBinSize)
    {
        var cells=new Dictionary<Vector2I,List<int>>();
        for(int i=0;i<spans.Count;i++)
        {
            var (from,to,width)=spans[i];
            var a=new Vector2(from.X,from.Z);var b=new Vector2(to.X,to.Z);
            var pad=Vector2.One*(width/2+padding);
            var first=ShaTinTerrainBin(a.Min(b)-pad,size);var last=ShaTinTerrainBin(a.Max(b)+pad,size);
            for(int z=first.Y;z<=last.Y;z++)for(int x=first.X;x<=last.X;x++)
            {
                var key=new Vector2I(x,z);
                if(!cells.TryGetValue(key,out var ids))cells[key]=ids=new();
                ids.Add(i);
            }
        }
        return cells;
    }

    private Color ShaTinTerrainColor(Vector3 position,Vector3 normal)
    {
        var low=new Color(ShaTinCountryParkAt(new(position.X,position.Z))?"557549":"899166");
        var high=new Color("64734b");
        float mottle=(Mathf.Sin(position.X*.021f+Mathf.Sin(position.Z*.016f))*Mathf.Sin(position.Z*.025f)+1)*.5f;
        var soil=low.Lerp(high,ShaTinFeather(position.Y/275)).Lightened(mottle*.13f);
        return soil.Lerp(new Color("888273"),ShaTinFeather((.84f-normal.Y)/.44f));
    }

    // Ease the ground up to the Lion Rock and Sun Tin Wai roads, which the district tables do not include.
    private void SeatShaTinSpans(HeightGrid ground,(Vector3 From,Vector3 To,float Width)[] spansToShape)
    {
        const float feather=58;
        var cells=ShaTinTerrainIndex(spansToShape,ground.Step+feather);
        for(int i=0;i<ground.Heights.Length;i++)
        {
            // Ground that starts under the flat city stays there.
            if(ground.Heights[i]<=DistrictUnderCity+.005f)continue;
            var at=ground.Origin+new Vector2(i%ground.Columns,i/ground.Columns)*ground.Step;
            if(!cells.TryGetValue(ShaTinTerrainBin(at),out var spans))continue;
            float nearest=float.PositiveInfinity,roadHeight=0,weight=0;
            foreach(int index in spans)
            {
                var (from,to,width)=spansToShape[index];
                var (height,distance)=OnSpan(from,to,at);
                distance-=width/2;
                if(distance>=nearest || distance>ground.Step+feather)continue;
                nearest=distance;roadHeight=height-.22f;
                weight=1-ShaTinFeather((distance-ground.Step)/feather);
            }
            ground.Heights[i]=Mathf.Lerp(ground.Heights[i],roadHeight,weight);
        }
    }

    private List<BoreCut> BuildShaTinTerrain()
    {
        var grid=_builtGround!;
        int columns=grid.Columns,rows=grid.Rows;
        float step=grid.Step;
        var heights=grid.Heights;
        var retainedSpans=ShaTinRetainedConnectionSpans().ToArray();
        SeatShaTinSpans(grid,_shaTinSurfaceSpans.Concat(_shaTinPortalSpans).Concat(retainedSpans).ToArray());
        // Before the roads are lowered into the ground, so that a pad cannot bury the hill road beside it.
        FitTatesCairnBuildingPads();
        // Keep the complete 32 m cells under the new ribbons below the road
        // surface. Dropping intersecting triangles would open holes on bends.
        static Vector2 Plan(Vector3 p)=>new(p.X,p.Z);
        foreach(string id in _districtSpeeds.Keys)
        {
            int index=_harbourRoadIndex[id];
            var road=HarbourRoads[index];
            // The hills stay whole over a lining. The open parts of a tunnel road lie in the ground like any other.
            bool bore=_districtBores.TryGetValue(index,out var lining);
            float margin=(road.Width/2+5)/step;
            for(int k=0;k<road.Points.Count;k++)
            {
                if(bore && !(k>0 && !lining.Lines(k-1) || k<road.Points.Count-1 && !lining.Lines(k)))continue;
                var point=road.Points[k];
                var at=(Plan(point)-grid.Origin)/step;
                int x0=Math.Max(0,Mathf.FloorToInt(at.X-margin)),x1=Math.Min(columns-1,Mathf.CeilToInt(at.X+margin));
                int z0=Math.Max(0,Mathf.FloorToInt(at.Y-margin)),z1=Math.Min(rows-1,Mathf.CeilToInt(at.Y+margin));
                for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)
                {
                    int i=z*columns+x;
                    heights[i]=Mathf.Min(heights[i],point.Y-.14f);
                }
            }
        }
        // Two banks on the edge of the flat city share lattice points with the
        // Tseung Lam Highway cutting and the harbour. Keep the dry side above the tide.
        foreach(var bank in new[]{new Vector2(8320,-160),new Vector2(5792,960)})
        {
            var cell=grid.Cell(bank);
            int i=cell.Y*columns+cell.X;
            heights[i]=Mathf.Max(heights[i],.07f);
            heights[i+1]=Mathf.Max(heights[i+1],.07f);
        }
        var vertices=new Vector3[heights.Length];
        for(int i=0;i<vertices.Length;i++)
            vertices[i]=new(grid.Origin.X+i%columns*step,heights[i],grid.Origin.Y+i/columns*step);
        var lined=new List<(Vector3 From,Vector3 To,float Width)>();
        var cuts=new List<BoreCut>();
        foreach(var (index,lining) in _districtBores)
        {
            var road=HarbourRoads[index];
            for(int i=lining.First;i<lining.Last;i++)lined.Add((road.Points[i],road.Points[i+1],road.Width));
            SurveyDistrictBore(index,lining,cuts);
        }

        // Refine terrain where a coarse triangle would intrude into a bore, pavement, or raised approach.
        var clearSpans=lined.Concat(_shaTinTunnelSpans).Concat(_shaTinDeckSpans).Concat(_shaTinSurfaceSpans).Concat(retainedSpans).ToArray();
        var roadCells=ShaTinTerrainIndex(clearSpans,step*1.5f);
        var cookedVertices=new List<Vector3>();var cookedNormals=new List<Vector3>();var cookedColors=new List<Color>();
        var indices=new List<int>();
        var corners=new Dictionary<int,int>();
        ShaTinWaterCell? water=null;
        int faces=0,openings=0;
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
                bool covered=span<lined.Count+_shaTinTunnelSpans.Count;
                if(high<Mathf.Min(from.Y,to.Y)-.1f || (covered && low>Mathf.Max(from.Y,to.Y)+ShaTinTrimHeight))continue;
                var closest=Geometry2D.GetClosestPointToSegment(center,Plan(from),Plan(to));
                if(center.DistanceTo(closest)>=radius+width/2+.35f)continue;
                trim=span<lined.Count;
                return true;
            }
            return false;
        }
        int Vertex(Vector3 position,Vector3 normal,Color color)
        {
            int index=cookedVertices.Count;
            cookedVertices.Add(position);cookedNormals.Add(normal);cookedColors.Add(color);
            return index;
        }
        // Normals come from the whole lattice, so the chunks shade as one surface.
        int Corner(int x,int z)
        {
            int i=z*columns+x;
            if(corners.TryGetValue(i,out int index))return index;
            var across=vertices[z*columns+Math.Min(x+1,columns-1)]-vertices[z*columns+Math.Max(0,x-1)];
            var along=vertices[Math.Min(z+1,rows-1)*columns+x]-vertices[Math.Max(0,z-1)*columns+x];
            var normal=along.Cross(across).Normalized();
            return corners[i]=Vertex(vertices[i],normal,ShaTinTerrainColor(vertices[i],normal));
        }
        int Midpoint(int a,int b)=>Vertex((cookedVertices[a]+cookedVertices[b])/2,
            (cookedNormals[a]+cookedNormals[b]).Normalized(),cookedColors[a].Lerp(cookedColors[b],.5f));
        void AddGroundFace(int a,int b,int c,bool trim=false)
        {
            var shore=water;
            if(!trim && shore==null)
            {
                indices.Add(a);indices.Add(b);indices.Add(c);
                return;
            }
            // Clip in the triangle's local coordinates. Even a 4 m triangle can touch both bores.
            var at=Plan(cookedVertices[a]);var ab=Plan(cookedVertices[b])-at;var ac=Plan(cookedVertices[c])-at;
            var dry=trim?TrimToBores(cuts,cookedVertices[a],cookedVertices[b],cookedVertices[c]):new() {new[]{Vector2.Zero,ab,ac}};
            foreach(var part in shore?.Parts??Enumerable.Empty<Vector2[]>())
            {
                var outline=part.Select(p=>p-at).ToArray();
                var parts=new List<Vector2[]>();
                foreach(var ring in dry)parts.AddRange(Geometry2D.ClipPolygons(ring,outline));
                dry=parts;
            }
            float area=ab.Cross(ac);
            int GroundVertex(Vector2 local)
            {
                if(local==Vector2.Zero)return a;
                if(local==ab)return b;
                if(local==ac)return c;
                float u=local.Cross(ac)/area,v=ab.Cross(local)/area,w=1-u-v;
                var position=cookedVertices[a]*w+cookedVertices[b]*u+cookedVertices[c]*v;
                var normal=(cookedNormals[a]*w+cookedNormals[b]*u+cookedNormals[c]*v).Normalized();
                return Vertex(new(at.X+local.X,position.Y,at.Y+local.Y),normal,cookedColors[a]*w+cookedColors[b]*u+cookedColors[c]*v);
            }
            foreach(var ring in dry)
            {
                if(Mathf.Abs(PlanArea(ring))<.002f)continue;
                var triangles=Geometry2D.TriangulatePolygon(ring);
                if(triangles.Length==0 || Geometry2D.IsPolygonClockwise(ring))
                    throw new InvalidOperationException($"Invalid ground fragment at {shore?.Body.Name??"tunnel"} near {at}");
                var points=ring.Select(GroundVertex).ToArray();
                for(int i=0;i<triangles.Length;i+=3)
                {
                    indices.Add(points[triangles[i]]);indices.Add(points[triangles[i+1]]);indices.Add(points[triangles[i+2]]);
                }
                if(shore==null)continue;
                float bed=shore.Body.Bed;
                for(int i=0;i<points.Length;i++)
                {
                    var from=cookedVertices[points[i]];var to=cookedVertices[points[(i+1)%points.Length]];
                    var direction=Plan(to)-Plan(from);
                    bool upFrom=from.Y>bed+.001f,upTo=to.Y>bed+.001f;
                    if((!upFrom && !upTo) || direction.LengthSquared()<.000001f || !shore.IsBank(Plan(from),Plan(to)))continue;
                    var facing=new Vector3(direction.Y,0,-direction.X).Normalized();
                    var color=new Color("77705d");
                    int topA=Vertex(from,facing,color),topB=Vertex(to,facing,color);
                    int bedA=Vertex(new(from.X,bed,from.Z),facing,color);
                    int bedB=Vertex(new(to.X,bed,to.Z),facing,color);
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

        var material=new StandardMaterial3D {VertexColorUseAsAlbedo=true,Roughness=.96f,
            AlbedoTexture=GD.Load<Texture2D>("res://Assets/Textures/park-ground.png"),
            Uv1Triplanar=true,Uv1WorldTriplanar=true,Uv1Scale=new(.17f,.17f,.17f)};
        var terrain=new Node3D {Name="ShaTinCountrysideGround"};
        AddChild(terrain);
        var body=new StaticBody3D {Name="TerrainSupport",CollisionLayer=1|BusController.GroundSurface};terrain.AddChild(body);
        for(int top=0;top<rows-1;top+=ShaTinChunkCells)
        for(int left=0;left<columns-1;left+=ShaTinChunkCells)
        {
            corners.Clear();cookedVertices.Clear();cookedNormals.Clear();cookedColors.Clear();indices.Clear();
            for(int z=top;z<Math.Min(top+ShaTinChunkCells,rows-1);z++)
            for(int x=left;x<Math.Min(left+ShaTinChunkCells,columns-1);x++)
            {
                // The baked grid says where ground is drawn: road lowering can take a whole cell below the city.
                if(!_districtGround!.Covers(x,z))continue;
                _shaTinWaterCells.TryGetValue(new(x,z),out water);
                if(water is {Parts:null})continue;
                int a=Corner(x,z),b=Corner(x+1,z),c=Corner(x,z+1),d=Corner(x+1,z+1);
                AddFace(a,b,c,3);AddFace(b,d,c,3);
            }
            if(indices.Count==0)continue;
            // Chunk-local vertices keep single precision at the far edge of the lattice.
            var corner=new Vector3(grid.Origin.X+left*step,0,grid.Origin.Y+top*step);
            var arrays=new Godot.Collections.Array();arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex]=cookedVertices.Select(p=>p-corner).ToArray();
            arrays[(int)Mesh.ArrayType.Normal]=cookedNormals.ToArray();
            arrays[(int)Mesh.ArrayType.Color]=cookedColors.ToArray();
            arrays[(int)Mesh.ArrayType.Index]=indices.ToArray();
            var mesh=new ArrayMesh();mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles,arrays);
            terrain.AddChild(new MeshInstance3D {Position=corner,Mesh=mesh,MaterialOverride=material});
            body.AddChild(new CollisionShape3D {Position=corner,Shape=mesh.CreateTrimeshShape()});
            faces+=indices.Count/3;
        }
        GD.Print($"ANTILA_SHA_TIN_TERRAIN: {columns}×{rows} district lattice, {faces} ground faces in {body.GetChildCount()} chunks, {openings} road-cut triangles, peak {heights.Max():0.0} m");
        return cuts;
    }

    // True away from every road, whose ground is refined, cut or lowered.
    private Func<Vector2,bool> DistrictRoadClearance()=>ClearOfSpans(
        HarbourRoads.SelectMany(road=>road.Points.Zip(road.Points.Skip(1),(from,to)=>(From:from,To:to,road.Width))).ToArray(),24);

    // True farther than reach from the sides of all these spans.
    private static Func<Vector2,bool> ClearOfSpans((Vector3 From,Vector3 To,float Width)[] spans,float reach)
    {
        var cells=ShaTinTerrainIndex(spans,reach);
        return at=>!cells.TryGetValue(ShaTinTerrainBin(at),out var near) || near.All(i=>
            at.DistanceTo(Geometry2D.GetClosestPointToSegment(at,new(spans[i].From.X,spans[i].From.Z),new(spans[i].To.X,spans[i].To.Z)))>spans[i].Width/2+reach);
    }

    // Rays across the lattice. The ground is solid where it is drawn, also along the chunk borders.
    private void CheckDistrictGround(PhysicsDirectSpaceState3D space)
    {
        var grid=_builtGround!;
        var open=DistrictRoadClearance();
        using var ray=new PhysicsRayQueryParameters3D {CollisionMask=1};
        bool Dry(int x,int z)=>_districtGround!.Covers(x,z) && !_shaTinWaterCells.ContainsKey(new(x,z));
        int Probe(float x,float z)
        {
            var at=grid.Origin+new Vector2(x,z)*grid.Step;
            if(!open(at))return 0;
            float height=grid.HeightAt(at);
            // The flat city's own ground lies at zero.
            if(Mathf.Abs(height)<.03f)return 0;
            ray.From=new(at.X,height+.02f,at.Y);ray.To=new(at.X,height-.1f,at.Y);
            using var hit=space.IntersectRay(ray);
            if(hit.Count==0 || (hit["collider"].AsGodotObject() as Node)?.GetParent()?.Name!="ShaTinCountrysideGround" ||
                Mathf.Abs(hit["position"].AsVector3().Y-height)>.02f)
                throw new InvalidOperationException($"District ground is missing at ({at.X:0.00}, {height:0.00}, {at.Y:0.00})");
            return 1;
        }
        int spread=0,borders=0;
        for(int z=3;z<grid.Rows-1;z+=13)for(int x=5;x<grid.Columns-1;x+=17)
            if(Dry(x,z))spread+=Probe(x+.3f,z+.6f);
        for(int x=ShaTinChunkCells;x<grid.Columns-1;x+=ShaTinChunkCells)
        for(int z=0;z<grid.Rows-1;z++)
            if(Dry(x-1,z) && Dry(x,z))borders+=Probe(x,z+.4f);
        for(int z=ShaTinChunkCells;z<grid.Rows-1;z+=ShaTinChunkCells)
        for(int x=0;x<grid.Columns-1;x++)
            if(Dry(x,z-1) && Dry(x,z))borders+=Probe(x+.4f,z);
        if(spread<500 || borders<3000)throw new InvalidOperationException($"Too few ground probes, {spread} and {borders}");
        GD.Print($"ANTILA_DISTRICT_GROUND_OK: {spread} spread probes and {borders} along chunk borders");
    }

    private async Task CheckShaTinTerrain()
    {
        if(!HasShaTinDrive)throw new Exception("The Lion Rock Tunnel drive must be available");
        var space=GetWorld3D().DirectSpaceState;
        CheckDistrictGround(space);
        await CheckDistrictWater(space);
        CheckShaTinRiver(space);
        CheckTaiWaiArrival();
        await CheckHillFoot();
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
        foreach(var plan in new[]{new Vector2(1867.17f,-6418.65f),new Vector2(2018.82f,-6519.76f),new Vector2(2156,-6622.52f)})
        {
            var at=new Vector3(plan.X,ShaTinGroundHeight(plan),plan.Y);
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

    // The old flat ground carries on just below the foot of the hills behind Kowloon. The tilt has to follow the hill.
    private async Task CheckHillFoot()
    {
        var at=new Vector2(-766,-5476);
        float Height(Vector2 offset)=>ShaTinGroundHeight(at+offset);
        var uphill=new Vector2(Height(new(1,0))-Height(new(-1,0)),Height(new(0,1))-Height(new(0,-1))).Normalized();
        var reach=uphill*VehicleProfile.Bus.PitchSpan;
        float slope=Mathf.Atan2(Height(reach)-Height(-reach),reach.Length()*2);
        Bus.ResetAt(new(at.X,Height(default),at.Y),Mathf.Atan2(-uphill.X,-uphill.Y));Bus.SetPaused(false);Bus.AutomaticTest=true;
        for(int i=0;i<40;i++)await ToSignal(GetTree(),SceneTree.SignalName.PhysicsFrame);
        float pitch=Bus.Rotation.X;Bus.AutomaticTest=false;Bus.SetPaused(true);
        if(slope<.08f || !Bus.IsOnFloor() || Mathf.Abs(pitch-slope)>.02f)
            throw new Exception($"Wrong tilt at the foot of a hill at {Bus.Position}: {pitch:0.000}, expected {slope:0.000}");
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
