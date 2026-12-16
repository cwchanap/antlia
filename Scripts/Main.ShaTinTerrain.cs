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
    private float[] _shaTinNorthSurvey=Array.Empty<float>();
    public bool HasShaTinCountryside=>_shaTinGround.Length>0;
    public bool HasShaTinDrive=>HasHarbourDrive(ShaTinDriveIndex);
    private int RetainedHarbourRoadCount=>HarbourRoads.Count-_shaTinRoads.Count;

    private void LoadShaTinMap()
    {
        if(!FileAccess.FileExists(ShaTinTerrainPath))return;
        using var document=JsonDocument.Parse(FileAccess.GetFileAsBytes(ShaTinTerrainPath));
        var data=document.RootElement;
        var origin=data.GetProperty("origin");
        _shaTinTerrainOrigin=new(origin[0].GetSingle(),origin[1].GetSingle());
        _shaTinTerrainColumns=data.GetProperty("columns").GetInt32();
        _shaTinTerrainRows=data.GetProperty("rows").GetInt32();
        _shaTinTerrainStep=data.GetProperty("step").GetSingle();
        _shaTinSurvey=data.GetProperty("heights").EnumerateArray().Select(height=>height.GetSingle()).ToArray();
        if(!_shaTinTerrainOrigin.IsFinite() || !float.IsFinite(_shaTinTerrainStep) || _shaTinTerrainStep<=0 ||
            _shaTinTerrainColumns<2 || _shaTinTerrainRows<2 || _shaTinSurvey.Length!=(long)_shaTinTerrainColumns*_shaTinTerrainRows ||
            _shaTinSurvey.Any(height=>!float.IsFinite(height) || height< -20 || height>750))
            throw new Exception("Invalid Lands Department Sha Tin terrain grid");
        if(data.TryGetProperty("north_context",out var context))
        {
            int northRows=context.GetProperty("rows").GetInt32();
            _shaTinNorthSurvey=context.GetProperty("heights").EnumerateArray().Select(height=>height.GetSingle()).ToArray();
            if(northRows<2 || _shaTinNorthSurvey.Length!=(long)northRows*_shaTinTerrainColumns ||
                _shaTinNorthSurvey.Any(height=>!float.IsFinite(height) || height< -20 || height>750))
                throw new Exception("Invalid Lands Department terrain north of Sha Tin");
        }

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
    }

    private void BuildShaTinCountryside()
    {
        if(_shaTinSurvey.Length==0)return;
        LoadShaTinLandscape();
        if(HasShaTinRoads)BuildShaTinRoadMeshes();
        BuildShaTinTerrain();
        BuildShaTinLandscape();
        BuildShaTinVegetation();
        if(!HasShaTinRoads)return;
        BuildTaiWaiArrival();
        using var extension=JsonDocument.Parse(FileAccess.GetFileAsBytes("res://Data/sun-tin-wai.json"));
        var sunTinWai=extension.RootElement;
        BuildSunTinWai(sunTinWai.GetProperty("buildings"),sunTinWai.GetProperty("trees"));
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
        (-1600,-5975),(-250,-5975),(375,-6075),(820,-5680),(1020,-5780),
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

        float ShapeHeight(Vector2 at,float survey)
        {
            float blend=ShaTinFeather((ShaTinSeamZ(at.X)-at.Y)/175);
            float tatesRidge=ShaTinFeather((at.X-4100)/500)*ShaTinFeather((-at.Y-6730)/190)*ShaTinFeather((survey-165)/120);
            blend=Mathf.Max(blend,tatesRidge);
            float natural=Mathf.Lerp(underCity,Mathf.Max(.04f,survey),blend);
            if(ShaTinRiverAt(at))natural=ShaTinRiverBedHeight;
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
            float height=ShapeHeight(at,Mathf.Max(0,_shaTinSurvey[i]-8)*.8f);
            _shaTinGround[i]=height;
            vertices[i]=new(at.X,height,at.Y);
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
        var clearSpans=_shaTinTunnelSpans.Concat(_shaTinDeckSpans).Concat(_shaTinSurfaceSpans).Concat(retainedSpans).ToArray();
        var roadCells=ShaTinTerrainIndex(clearSpans,step*1.5f);
        var cookedVertices=vertices.ToList();var cookedNormals=normals.ToList();var cookedColors=colors.ToList();
        int openings=0;
        static Vector2 Plan(Vector3 p)=>new(p.X,p.Z);
        bool ConflictsWithRoad(Vector3 a,Vector3 b,Vector3 c)
        {
            var center=(Plan(a)+Plan(b)+Plan(c))/3;
            if(!roadCells.TryGetValue(ShaTinTerrainBin(center),out var spans))return false;
            float low=Mathf.Min(a.Y,Mathf.Min(b.Y,c.Y)),high=Mathf.Max(a.Y,Mathf.Max(b.Y,c.Y));
            float radius=Mathf.Max(Plan(a).DistanceTo(center),Mathf.Max(Plan(b).DistanceTo(center),Plan(c).DistanceTo(center)));
            foreach(int span in spans)
            {
                var (from,to,width)=clearSpans[span];
                bool covered=span<_shaTinTunnelSpans.Count;
                if(high<Mathf.Min(from.Y,to.Y)-.1f || (covered && low>Mathf.Max(from.Y,to.Y)+ShaTinTunnelHeight+.3f))continue;
                var closest=Geometry2D.GetClosestPointToSegment(center,Plan(from),Plan(to));
                if(center.DistanceTo(closest)<radius+width/2+.35f)return true;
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
        void AddGroundFace(int a,int b,int c)
        {
            var at=Plan(cookedVertices[a]);var next=Plan(cookedVertices[b]);var last=Plan(cookedVertices[c]);
            if(!TryClipShaTinWaterTriangle(at,next,last,out var water,out var dry))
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
                bool raiseBank=water.IsReservoir && position.Y<water.SurfaceHeight && IsShaTinWaterBank(water,plan,plan);
                if(raiseBank)position.Y=water.SurfaceHeight;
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
                    throw new InvalidOperationException($"Invalid dry terrain fragment at the surveyed {water.NodeName} bank");
                var points=ring.Select(GroundVertex).ToArray();
                for(int i=0;i<faces.Length;i+=3)
                {
                    indices.Add(points[faces[i]]);indices.Add(points[faces[i+1]]);indices.Add(points[faces[i+2]]);
                }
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
            if(!ConflictsWithRoad(cookedVertices[a],cookedVertices[b],cookedVertices[c]))
            {
                AddGroundFace(a,b,c);
                return;
            }
            if(depth==0){openings++;return;}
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
        BuildShaTinNorthContext(vertices,normals,colors,material);
        GD.Print($"ANTILA_SHA_TIN_TERRAIN: {columns}×{rows} LandsD survey samples, {indices.Count/3} ground faces, {openings} road-cut triangles, peak {_shaTinGround.Max():0.0} m");
    }

    private void BuildShaTinNorthContext(Vector3[] seam,Vector3[] seamNormals,Color[] seamColors,Material material)
    {
        if(_shaTinNorthSurvey.Length==0)return;
        int columns=_shaTinTerrainColumns,rows=_shaTinNorthSurvey.Length/columns;
        float step=_shaTinTerrainStep;
        var positions=new Vector3[(rows+1)*columns];
        var normals=new Vector3[positions.Length];
        var colors=new Color[positions.Length];
        Array.Copy(seam,positions,columns);
        Array.Copy(seamNormals,normals,columns);
        Array.Copy(seamColors,colors,columns);
        for(int row=1;row<=rows;row++)for(int column=0;column<columns;column++)
        {
            int i=row*columns+column;
            float natural=Mathf.Max(.04f,(_shaTinNorthSurvey[(rows-row)*columns+column]-8)*.8f);
            float far=ShaTinFeather((rows-row)*step/416);
            float side=ShaTinFeather(Math.Min(column,columns-1-column)*step/320);
            float weight=far*Mathf.Lerp(1,side,ShaTinFeather(row*step/352));
            positions[i]=new(positions[column].X,Mathf.Lerp(.04f,natural,weight),_shaTinTerrainOrigin.Y-row*step);
        }
        for(int row=1;row<=rows;row++)for(int column=0;column<columns;column++)
        {
            int i=row*columns+column;
            var across=positions[row*columns+Math.Min(column+1,columns-1)]-positions[row*columns+Math.Max(0,column-1)];
            var along=positions[(row-1)*columns+column]-positions[Math.Min(row+1,rows)*columns+column];
            normals[i]=along.Cross(across).Normalized();
            colors[i]=ShaTinTerrainColor(positions[i],normals[i]);
        }

        using var surface=new SurfaceTool();
        surface.Begin(Mesh.PrimitiveType.Triangles);
        int faces=0;
        void Emit(Vector3 position,Vector3 normal,Color color)
        {
            surface.SetNormal(normal);surface.SetColor(color);surface.AddVertex(position);
        }
        static Vector2 Plan(Vector3 point)=>new(point.X,point.Z);
        void AddFace(int a,int b,int c)
        {
            var origin=Plan(positions[a]);var e=Plan(positions[b])-origin;var f=Plan(positions[c])-origin;
            if(!TryClipShaTinWaterTriangle(origin,origin+e,origin+f,out var water,out var dry))
            {
                Emit(positions[a],normals[a],colors[a]);Emit(positions[b],normals[b],colors[b]);Emit(positions[c],normals[c],colors[c]);
                faces++;return;
            }
            float divisor=e.Cross(f);
            (Vector3 Position,Vector3 Normal,Color Color) Interpolate(Vector2 point)
            {
                float u=point.Cross(f)/divisor,v=e.Cross(point)/divisor,w=1-u-v;
                var position=new Vector3(origin.X+point.X,positions[a].Y*w+positions[b].Y*u+positions[c].Y*v,origin.Y+point.Y);
                return (position,(normals[a]*w+normals[b]*u+normals[c]*v).Normalized(),colors[a]*w+colors[b]*u+colors[c]*v);
            }
            foreach(var polygon in dry)
            {
                var indices=Geometry2D.TriangulatePolygon(polygon);
                if(indices.Length==0 || Geometry2D.IsPolygonClockwise(polygon))
                    throw new InvalidOperationException("Invalid northern Shing Mun River bank fragment");
                var samples=polygon.Select(Interpolate).ToArray();
                for(int i=0;i<indices.Length;i+=3)
                {
                    for(int j=0;j<3;j++)
                    {var (position,normal,color)=samples[indices[i+j]];Emit(position,normal,color);}
                    faces++;
                }
                for(int i=0;i<samples.Length;i++)
                {
                    var from=samples[i].Position;var to=samples[(i+1)%samples.Length].Position;
                    var direction=Plan(to)-Plan(from);
                    if(direction.LengthSquared()<.000001f || !IsShaTinWaterBank(water,Plan(from),Plan(to)))continue;
                    var normal=new Vector3(direction.Y,0,-direction.X).Normalized();
                    var color=new Color("77705d");
                    var bedA=new Vector3(from.X,water.BedHeight,from.Z);
                    var bedB=new Vector3(to.X,water.BedHeight,to.Z);
                    Emit(from,normal,color);Emit(bedB,normal,color);Emit(to,normal,color);
                    Emit(from,normal,color);Emit(bedA,normal,color);Emit(bedB,normal,color);
                    faces+=2;
                }
            }
        }
        for(int row=0;row<rows;row++)for(int column=0;column<columns-1;column++)
        {
            int c=row*columns+column,a=c+columns,b=a+1,d=c+1;
            AddFace(a,b,c);AddFace(b,d,c);
        }
        AddChild(new MeshInstance3D {Name="ShaTinNorthernBackdrop",Mesh=surface.Commit(),MaterialOverride=material,
            CastShadow=GeometryInstance3D.ShadowCastingSetting.Off});
        GD.Print($"ANTILA_SHA_TIN_NORTH_CONTEXT: {rows} surveyed rows, {faces} visual ground faces");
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
        ShowRouteSelect();_UnhandledInput(shortcut);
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
                ShowRouteSelect();StartHarbourDrive(SunTinWaiIndex);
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
                EnsureBuildingsAt(position);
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
