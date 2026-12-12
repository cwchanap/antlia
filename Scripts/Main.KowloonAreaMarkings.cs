using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class Main
{
    private const float GradeMarkingLift=.025f;
    private const string ShunLeeMarkingFork="ShunLeeK51Fork";
    private readonly HashSet<string> _kowloonAreaLandDeckIds=new(StringComparer.Ordinal);

    private sealed class GradeMarkingFloor
    {
        private readonly (Vector3 Origin,Vector3 U,Vector3 V,float Determinant)[] _triangles;

        public GradeMarkingFloor(MeshInstance3D mesh)
        {
            var faces=mesh.Mesh.GetFaces();
            var transform=mesh.GlobalTransform;
            _triangles=new (Vector3,Vector3,Vector3,float)[faces.Length/3];
            for(int i=0;i<faces.Length;i+=3)
            {
                var origin=transform*faces[i];
                var u=transform*faces[i+1]-origin;
                var v=transform*faces[i+2]-origin;
                _triangles[i/3]=(origin,u,v,u.X*v.Z-u.Z*v.X);
            }
        }

        public bool TryPlace(Vector3 point,out Vector3 surface)
        {
            float best=.22f;
            surface=point;
            foreach(var (origin,u,v,determinant) in _triangles)
            {
                if(Mathf.Abs(determinant)<.0001f)continue;
                float x=point.X-origin.X,z=point.Z-origin.Z;
                float along=(x*v.Z-z*v.X)/determinant,across=(u.X*z-u.Z*x)/determinant;
                if(along<-.0001f || across<-.0001f || along+across>1.0001f)continue;
                float height=origin.Y+u.Y*along+v.Y*across;
                float difference=Mathf.Abs(height-point.Y);
                if(difference>=best)continue;
                best=difference;
                surface.Y=height+GradeMarkingLift;
            }
            return best<.22f;
        }

        public (Vector3 From,Vector3 To)[] BoundaryEdges()
        {
            var unmatched=new HashSet<(Vector3 From,Vector3 To)>();
            void AddEdge(Vector3 from,Vector3 to)
            {
                if(!unmatched.Remove((to,from)))unmatched.Add((from,to));
            }
            foreach(var (origin,u,v,_) in _triangles)
            {
                var left=origin+u;
                var right=origin+v;
                AddEdge(origin,left);
                AddEdge(left,right);
                AddEdge(right,origin);
            }
            return unmatched.ToArray();
        }
    }

    private (int Edges,int Joins,float Length) PaintShunLeeFork(
        IReadOnlyDictionary<string,GradeMarkingFloor> floors,
        IReadOnlyDictionary<string,List<(Vector3 Inner,Vector3 Outer)>> armStripes,
        Action<Vector3,Vector3,Vector3,Vector3,uint,string> addMark)
    {
        if(!floors.TryGetValue(ShunLeeMarkingFork,out var apron))return (0,0,0);
        var boundary=apron.BoundaryEdges();
        var seams=new Dictionary<Vector3,(string Arm,Vector3 OtherEnd)>();
        foreach(var (from,to) in boundary)
        {
            var middle=(from+to)/2;
            var outward=(to-from).Cross(Vector3.Up).Normalized()*.2f;
            if(apron.TryPlace(middle+outward,out _))outward=-outward;
            if(apron.TryPlace(middle+outward,out _))continue;
            var matching=armStripes.Keys.Where(id=>floors[id].TryPlace(middle+outward,out _)).Take(2).ToArray();
            if(matching.Length!=1)continue;
            seams.Add(from,(matching[0],to));
            seams.Add(to,(matching[0],from));
        }

        bool JoinArm(string arm,Vector3 inner,Vector3 outer)
        {
            var stripe=armStripes[arm];
            if(stripe.Count==0)return false;
            var middle=(inner+outer)/2;
            var nearest=stripe.MinBy(edge=>((edge.Inner+edge.Outer)/2).DistanceSquaredTo(middle));
            float gap=((nearest.Inner+nearest.Outer)/2).DistanceTo(middle);
            if(gap<.04f)return true;
            if(gap>.65f || (inner-outer).Normalized().Dot((nearest.Inner-nearest.Outer).Normalized())<.9f)return false;
            var floor=floors[arm];
            bool OnJoinedFloor(Vector3 point)=>apron.TryPlace(point,out _) || floor.TryPlace(point,out _);
            for(int step=0;step<=4;step++)
            {
                float at=step/4f;
                if(!OnJoinedFloor(inner.Lerp(nearest.Inner,at)) || !OnJoinedFloor(outer.Lerp(nearest.Outer,at)))return false;
            }
            addMark(inner,nearest.Inner,outer,nearest.Outer,1,"dedac5");
            return true;
        }

        int edges=0,joins=0;
        float length=0;
        foreach(var (from,to) in boundary)
        {
            if(!seams.TryGetValue(from,out var start) || !seams.TryGetValue(to,out var end) ||
                (start.Arm=="TD_99993")==(end.Arm=="TD_99993"))continue;
            // Only connect the outside shoulders of the incoming arm to its exits.
            // The seams themselves and the short edge between the branches stay clear.
            var startAcross=(start.OtherEnd-from).Normalized();
            var endAcross=(end.OtherEnd-to).Normalized();
            var a=from+startAcross*.63f;
            var b=from+startAcross*.47f;
            var c=to+endAcross*.63f;
            var d=to+endAcross*.47f;
            if(!apron.TryPlace(a,out a) || !apron.TryPlace(b,out b) ||
                !apron.TryPlace(c,out c) || !apron.TryPlace(d,out d))continue;
            float span=((a+b)/2).DistanceTo((c+d)/2);
            int samples=Mathf.CeilToInt(span);
            bool supported=true;
            for(int step=0;step<=samples;step++)
            {
                float along=step/(float)samples;
                if(!apron.TryPlace(a.Lerp(c,along),out _) || !apron.TryPlace(b.Lerp(d,along),out _))
                {
                    supported=false;
                    break;
                }
            }
            if(!supported)continue;
            addMark(a,c,b,d,1,"dedac5");
            edges++;
            if(JoinArm(start.Arm,a,b))joins++;
            if(JoinArm(end.Arm,c,d))joins++;
            length+=span;
        }
        return (edges,joins,length);
    }

    private void BuildKowloonAreaGradeMarkings()
    {
        if(BeforeKowloonGradeReview)return;
        var roadIds=_kowloonAreaUnderpassIds.Concat(_kowloonAreaLandDeckIds).ToHashSet(StringComparer.Ordinal);
        if(roadIds.Count==0)return;
        var floorNames=roadIds.Concat(_kowloonAreaJunctions.Values
            .Where(junction=>junction.Height<0 || junction.Name==ShunLeeMarkingFork).Select(junction=>junction.Name))
            .ToHashSet(StringComparer.Ordinal);
        var floors=new Dictionary<string,GradeMarkingFloor>(StringComparer.Ordinal);
        foreach(var mesh in _harbour.FindChildren("*","MeshInstance3D",true,false).Cast<MeshInstance3D>())
        {
            string name=mesh.Name;
            if(name.StartsWith("Road_",StringComparison.Ordinal) && floorNames.Contains(name[5..]))
                floors.Add(name[5..],new GradeMarkingFloor(mesh));
            else if(name.StartsWith("Paint_",StringComparison.Ordinal) && _kowloonAreaLandDeckIds.Contains(name[6..]) &&
                HarbourRoads[_harbourRoadIndex[name[6..]]].Width<6)mesh.Visible=false;
        }

        var batches=new Dictionary<(uint Layer,string Color),SurfaceTool>();
        void AddMark(Vector3 a,Vector3 b,Vector3 c,Vector3 d,uint layer,string color)
        {
            if(!batches.TryGetValue((layer,color),out var batch))
            {
                batch=new SurfaceTool();
                batch.Begin(Mesh.PrimitiveType.Triangles);
                batches.Add((layer,color),batch);
            }
            void AddFace(Vector3 first,Vector3 second,Vector3 third)
            {
                var normal=(third-first).Cross(second-first);
                if(Mathf.Abs(normal.Y)<.00001f)return;
                if(normal.Y<0){(second,third)=(third,second);normal=-normal;}
                normal=normal.Normalized();
                foreach(var vertex in new[]{first,second,third})
                {
                    batch.SetNormal(normal);
                    batch.AddVertex(vertex);
                }
            }
            AddFace(a,b,c);
            AddFace(c,b,d);
        }

        int edgeStripes=0;
        var forkStripes=_kowloonAreaTrimmedSegments.Where(entry=>entry.Value.Name==ShunLeeMarkingFork)
            .Select(entry=>entry.Key.Id).Distinct().ToDictionary(id=>id,
                _=>new List<(Vector3 Inner,Vector3 Outer)>(),StringComparer.Ordinal);
        foreach(var id in roadIds.Order(StringComparer.Ordinal))
        {
            var road=HarbourRoads[_harbourRoadIndex[id]];
            var floor=floors[id];
            var points=road.Points;
            var sides=points.Select((_,i)=>(points[Math.Min(i+1,points.Count-1)]-points[Math.Max(i-1,0)])
                .Cross(Vector3.Up).Normalized()).ToArray();
            for(int i=1;i<points.Count;i++)
            {
                bool forkArm=forkStripes.TryGetValue(id,out var armStripes);
                if(!forkArm && _kowloonAreaTrimmedSegments.ContainsKey((id,i-1)))continue;
                var from=points[i-1];
                var to=points[i];
                int count=Math.Max(1,Mathf.CeilToInt(from.DistanceTo(to)/1.8f));
                foreach(float sign in new[]{-1f,1f})
                {
                    bool StripeEnd(float t,out Vector3 inner,out Vector3 outer)
                    {
                        var point=from.Lerp(to,t);
                        var side=sides[i-1].Lerp(sides[i],t).Normalized()*sign;
                        inner=outer=point;
                        if(!floor.TryPlace(point,out _))return false;
                        float edge=0,limit=road.Width/2+1;
                        for(int step=0;step<9;step++)
                        {
                            float offset=(edge+limit)/2;
                            if(floor.TryPlace(point+side*offset,out _))edge=offset;
                            else limit=offset;
                        }
                        return edge>1 && floor.TryPlace(point+side*(edge-.63f),out inner) &&
                            floor.TryPlace(point+side*(edge-.47f),out outer);
                    }
                    bool previous=StripeEnd(0,out var a,out var b);
                    for(int step=1;step<=count;step++)
                    {
                        float at=step/(float)count;
                        bool valid=StripeEnd(at,out var c,out var d);
                        var startInner=a;var startOuter=b;var endInner=c;var endOuter=d;
                        if(forkArm && previous!=valid)
                        {
                            // The exporter resamples these arms before cutting the apron seam.
                            // Fit the partial last stripe to the imported floor instead of a whole source segment.
                            float low=(step-1)/(float)count,high=at;
                            for(int search=0;search<8;search++)
                            {
                                float middle=(low+high)/2;
                                bool fitted=StripeEnd(middle,out var inner,out var outer);
                                if(fitted==previous)low=middle;
                                else high=middle;
                                if(!fitted)continue;
                                if(previous)(endInner,endOuter)=(inner,outer);
                                else (startInner,startOuter)=(inner,outer);
                            }
                        }
                        if(previous && valid || forkArm && previous!=valid)
                        {
                            var middle=(startInner+startOuter+endInner+endOuter)/4;
                            bool covered=InsideKowloonAreaCover(middle+Vector3.Up*2);
                            bool shared=covered && _kowloonAreaSharedTunnelWalls.TryGetValue(id,out var peers) &&
                                peers.Any(peer=>peer!=id && floors[peer].TryPlace(middle,out _));
                            if(!shared && (!forkArm || (startInner-endInner).LengthSquared()>.0001f))
                            {
                                AddMark(startInner,endInner,startOuter,endOuter,covered?2u:1u,"dedac5");
                                if(armStripes!=null)
                                {
                                    armStripes.Add((startInner,startOuter));
                                    armStripes.Add((endInner,endOuter));
                                }
                                edgeStripes++;
                            }
                        }
                        previous=valid;
                        (a,b)=(c,d);
                    }
                }
            }
        }
        var (forkEdges,forkJoins,forkLength)=PaintShunLeeFork(floors,forkStripes,AddMark);
        if(forkEdges>0)GD.Print($"ANTILA_SHUN_LEE_FORK_MARKINGS: {forkEdges} outside edges, {forkJoins} joined stripe ends, {forkLength:0.0} m of fitted line");

        int portalPairs=0;
        var portals=new List<Vector3>();
        foreach(var path in _kowloonAreas.SelectMany(area=>area.Connections)
            .Where(path=>path.Any(id=>_kowloonAreaUnderpassIds.Contains(id.TrimStart('-')))))
        {
            var points=SourcePath(path);
            bool Covered(Vector3 point)=>InsideKowloonAreaCover(point+Vector3.Up*2);
            var cover=points.Zip(points.Skip(1),(a,b)=>Covered((a+b)/2)).ToArray();
            for(int i=1;i<points.Count-1;i++)
            {
                if(cover[i-1]==cover[i] || portals.Any(point=>point.DistanceTo(points[i])<1))continue;
                int direction=cover[i]?-1:1;
                var marked=new List<float>();
                foreach(float distance in new[]{1.25f,2.75f,2f,3.5f,1f,1.85f})
                {
                    if(marked.Any(other=>Mathf.Abs(other-distance)<1.25f))continue;
                    int segment=i;
                    float remaining=distance;
                    while(segment+direction>=0 && segment+direction<points.Count &&
                        points[segment].DistanceTo(points[segment+direction])<remaining)
                    {
                        remaining-=points[segment].DistanceTo(points[segment+direction]);
                        segment+=direction;
                    }
                    if(segment+direction<0 || segment+direction>=points.Count)continue;
                    var forward=(points[segment+direction]-points[segment]).Normalized();
                    var center=points[segment]+forward*remaining;
                    if(Covered(center))continue;
                    var right=forward.Cross(Vector3.Up).Normalized();
                    var corners=new List<Vector3>();
                    foreach(float sign in new[]{-1f,1f})
                    {
                        var a=center+right*sign*3.35f-forward*.55f;
                        var b=center+right*sign*3.75f+forward*.55f;
                        foreach(var p in new[]{a-right*.12f,b-right*.12f,a+right*.12f,b+right*.12f})
                        {
                            if(Covered(p))continue;
                            foreach(var floor in floors.Values)
                                if(floor.TryPlace(p,out var surface)){corners.Add(surface);break;}
                        }
                    }
                    if(corners.Count!=8)continue;
                    AddMark(corners[0],corners[1],corners[2],corners[3],1,"eee9d6");
                    AddMark(corners[4],corners[5],corners[6],corners[7],1,"eee9d6");
                    portalPairs++;
                    marked.Add(distance);
                    if(marked.Count==2)break;
                }
                if(marked.Count>0)portals.Add(points[i]);
            }
        }

        // Keep the lower Gloucester lane visibly separate from the descending ramp.
        // Taper the stripe back to the full shoulder beyond the shared span.
        if(_harbourRoadIndex.TryGetValue(GloucesterLower,out int lower))
        {
            var points=HarbourRoads[lower].Points;
            Vector3 Edge(int i,float inset)
            {
                var left=(points[i-1]-points[i+1]).Cross(Vector3.Up).Normalized();
                float blend=Mathf.SmoothStep(8,13,i)*Mathf.SmoothStep(0,6,32-i);
                return points[i]+left*(Mathf.Lerp(5.65f,3.4f,blend)-inset)+Vector3.Up*GradeMarkingLift;
            }
            for(int i=8;i<32;i++)AddMark(Edge(i,0),Edge(i+1,0),Edge(i,.16f),Edge(i+1,.16f),1,"eee9d6");
        }

        var markings=new Node3D {Name="KowloonGradeMarkings"};
        AddChild(markings);
        foreach(var ((layer,color),batch) in batches)
        {
            markings.AddChild(new MeshInstance3D {
                Mesh=batch.Commit(),Layers=layer,CastShadow=GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride=new StandardMaterial3D {AlbedoColor=new(color),Roughness=.95f}
            });
            batch.Dispose();
        }
        if(SelfTest && (edgeStripes==0 || _kowloonAreaCoveredSections.Count>0 && portals.Count==0))
            throw new Exception("Kowloon grade markings need fitted road edges and exposed tunnel approaches");
        if(SelfTest && floors.ContainsKey(ShunLeeMarkingFork) && (forkEdges!=2 || forkJoins!=4))
            throw new Exception("Shun Lee K51 fork markings must connect both outside shoulders");
        GD.Print($"ANTILA_KOWLOON_GRADE_MARKINGS: {edgeStripes} fitted edge strips, {portalPairs} marking pairs at {portals.Count} portals");
    }
}
