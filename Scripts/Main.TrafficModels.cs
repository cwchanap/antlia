using Godot;
using System.Collections.Generic;
using static TrafficKind;

public partial class Main
{
    private readonly Dictionary<(TrafficKind,string),ArrayMesh> _trafficMeshes=new();

    private Node3D TrafficModel(TrafficVehicle vehicle,int variant)
    {
        var kind=vehicle.Kind;
        string[] palette=kind switch
        {
            DoubleDecker=>["b52a24"],
            Taxi=>["b41822"],
            Minibus=>["06744f","b4232c"],
            Van=>["bcc4c4","94abb5","324866"],
            _=>["2a5e92","d5d4cd","962d38","49535e","8aa3aa","245b55"]
        };
        string paint=palette[variant%palette.Length];
        var key=(kind,paint);
        if(!_trafficMeshes.TryGetValue(key,out var mesh))
        {
            using var surface=new SurfaceTool();
            _trafficMeshes[key]=mesh=new TrafficMesh(surface,kind,vehicle.Size,new(paint)).Build();
        }
        var model=new MeshInstance3D {Mesh=mesh,Name=kind.ToString()};
        float w=vehicle.Size.X/2,l=vehicle.HalfLength;
        void Sign(string text,Vector3 at,float scale,string color,float yaw=0,float range=40)
        {
            var sign=Label(model,text,at,scale);
            sign.Rotation=new(0,yaw,0);
            sign.Modulate=new(color);
            sign.VisibilityRangeEnd=range;
            sign.CastShadow=GeometryInstance3D.ShadowCastingSetting.Off;
        }
        if(kind==DoubleDecker)
        {
            var bus=InstantiateAsset("bus");
            bus.AddChild(model);
            if(vehicle.Direction<0)
            {
                // Cover the baked northbound blinds only on southbound traffic.
                Box(bus,new(0,2.59f,-5.415f),new(2.15f,.35f,.01f),"0b0d0c");
                Box(bus,new(0,3.7f,5.405f),new(.7f,.3f,.01f),"0b0d0c");
                Sign("S1  STAR FERRY",new(0,2.59f,-5.425f),.0045f,"f2b53a",Mathf.Pi,115);
                Sign("S1",new(0,3.7f,5.415f),.0048f,"f2b53a",0,115);
            }
            foreach(int s in new[]{-1,1})
                Sign("九 龍     K O W L O O N",new(s*1.29f,2.56f,.7f),.0044f,"9f1f20",s*Mathf.Pi/2,75);
            Sign("HK 1024",new(0,.55f,5.407f),.0024f,"15191d");
            return bus;
        }

        string prefix=kind switch {Taxi=>"TX",Van=>"KV",Minibus=>"PL",_=>"MC"};
        string plate=$"{prefix} {1827+variant*731}";
        Sign(plate,new(0,.535f,-l-.065f),.0023f,"12171c",Mathf.Pi,25);
        Sign(plate,new(0,.625f,l+.065f),.0023f,"12171c",0,25);
        if(kind==Minibus)
        {
            Sign(vehicle.Direction>0?"8   佐敦  JORDAN":"8   尖沙咀  TST",new(0,2.375f,-l+.283f),.0038f,"ffca59",Mathf.Pi,85);
            Sign("8",new(0,2.15f,l-.023f),.0052f,"ffca59",0,75);
            foreach(int s in new[]{-1,1})
                Sign("公共小型巴士 十九座位    PUBLIC LIGHT BUS 19 SEATS",new(s*(w-.069f),2.47f,.14f),.0035f,"fff7de",s*Mathf.Pi/2,55);
        }
        if(kind==Van)
        {
            foreach(int s in new[]{-1,1})
                Sign("速遞  EXPRESS",new(s*(w-.022f),1.55f,1.02f),.00315f,new Color(paint).B<=.6f?"18344a":"fff8eb",s*Mathf.Pi/2);
        }
        if(kind==Taxi)
        {
            Sign("TAXI",new(0,1.717f,-.122f),.0027f,"a3141b",Mathf.Pi);
            Sign("TAXI",new(0,1.717f,.122f),.0027f,"a3141b");
            foreach(int s in new[]{-1,1})
                Sign("的 士   TAXI",new(s*(w+.01f),.742f,-.52f),.0031f,"fff8eb",s*Mathf.Pi/2);
        }
        return model;
    }

    // Bake the small parts into the same surface as the paint. Only the lettering varies per instance.
    private sealed class TrafficMesh(SurfaceTool mesh,TrafficKind kind,Vector3 size,Color paint)
    {
        private readonly float w=size.X/2,l=size.Z/2,h=size.Y;
        private readonly bool sedan=kind is Car or Taxi,mini=kind==Minibus;
        private readonly Color body=kind==Minibus?new("d6c69e"):paint;
        private readonly float belt=kind switch {Minibus=>1.27f,Van=>1.11f,Taxi=>.98f,_=>.93f};
        private static readonly Color Rubber=new("16191f"),Steel=new("859299"),Chrome=new("b3bec2"),
            Shadow=new("303941"),Lamp=new("f8e7b7"),Tail=new("bb1421"),Amber=new("ed8624");

        public ArrayMesh Build()
        {
            mesh.Begin(Mesh.PrimitiveType.Triangles);
            mesh.SetMaterial(new StandardMaterial3D {VertexColorUseAsAlbedo=true,Roughness=.52f});
            if(kind==DoubleDecker)BusTrim();
            else
            {
                Body();
                Lights();
                if(mini)MinibusTrim();
                if(kind==Van)VanTrim();
            }
            Wheels();
            mesh.Index();
            return mesh.Commit();
        }

        private void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color color,Color? top=null)
        {
            mesh.SetNormal((c-a).Cross(b-a).Normalized());
            mesh.SetColor(color);
            mesh.AddVertex(a);mesh.AddVertex(b);
            if(top.HasValue)mesh.SetColor(top.Value);
            mesh.AddVertex(c);
            if(c==d)return;
            if(top.HasValue)mesh.SetColor(color);
            mesh.AddVertex(a);
            if(top.HasValue)mesh.SetColor(top.Value);
            mesh.AddVertex(c);mesh.AddVertex(d);
        }

        // Horizontal sections, clockwise from the front. Forward is local -Z.
        private static Vector3[] Ring(float y,float width,float front,float back,float bevel=.12f)=>
        [
            new(-width+bevel,y,front),new(width-bevel,y,front),new(width,y,front+bevel),new(width,y,back-bevel),
            new(width-bevel,y,back),new(-width+bevel,y,back),new(-width,y,back-bevel),new(-width,y,front+bevel)
        ];
        private void Band(Vector3[] lower,Vector3[] upper,Color color)
        {
            for(int i=0;i<8;i++)
            {
                int j=(i+1)%8;
                Face(lower[i],lower[j],upper[j],upper[i],color);
            }
        }
        private void Lid(Vector3[] ring,Color color)
        {
            for(int i=1;i<7;i++)Face(ring[0],ring[i],ring[i+1],ring[i+1],color);
        }
        private void Trim(float x,float y,float z,float width,float height,float depth,Color color)
        {
            Vector3 a=new(x-width/2,y-height/2,z-depth/2),b=new(x+width/2,y-height/2,z-depth/2);
            var up=Vector3.Up*height;var back=Vector3.Back*depth;
            Face(a,b,b+up,a+up,color);
            Face(b,b+back,b+back+up,b+up+back,color);
            Face(b+back,a+back,a+back+up,b+back+up,color);
            Face(a+back,a,a+up,a+back+up,color);
            Face(a+up,b+up,b+up+back,a+up+back,color);
            Face(a+back,b+back,b,a,color);
        }

        // Map the rubber seal, sky tint, sun strip and wipers onto the actual sloped pane.
        private void Pane(Vector3 a,Vector3 b,Vector3 c,Vector3 d,bool windshield=false)
        {
            var normal=(c-a).Cross(b-a).Normalized();
            float u=.033f/a.DistanceTo(b),v=.034f/a.DistanceTo(d);
            Vector3 P(float x,float y,float offset)=>a.Lerp(b,x).Lerp(d.Lerp(c,x),y)+normal*offset;
            void Strip(float x,float y,float right,float top,float offset,Color bottom,Color? highlight=null)=>
                Face(P(x,y,offset),P(right,y,offset),P(right,top,offset),P(x,top,offset),bottom,highlight);
            Face(a,b,c,d,Rubber);
            Strip(u,v,1-u,1-v,.006f,new("10202b"),new Color("486471"));
            Strip(u,.83f,1-u,1-v,.009f,new("2a414e"));
            if(!windshield)return;
            for(int i=0;i<2;i++)
            {
                float x=.075f+i*.45f;
                Face(P(x,.04f,.018f),P(x+.04f,.04f,.018f),P(x+.26f,.16f,.018f),P(x+.22f,.16f,.018f),Rubber);
                Face(P(x+.08f,.109f,.022f),P(x+.39f,.166f,.022f),P(x+.39f,.19f,.022f),P(x+.08f,.133f,.022f),Rubber);
            }
        }

        private void Body()
        {
            var sill=Ring(.26f,w-.07f,-l+.09f,l-.09f);
            var bumper=Ring(.43f,w,-l,l);
            var waist=Ring(belt-.085f,w,-l,l);
            var shoulder=Ring(belt,w-.026f,-l+.135f,l-.06f);
            Band(sill,bumper,Rubber);Band(bumper,waist,body);
            Band(waist,shoulder,body);Lid(shoulder,body);
            float front=sedan?-1.33f:-l+.24f,back=sedan?1.66f:l-.055f;
            float topFront=front+(kind==Taxi?.49f:sedan?.68f:mini?.17f:.49f);
            float topBack=back-(kind==Taxi?.39f:sedan?.58f:.05f);
            float roofY=h-(mini?.32f:.095f),cabin=w-(sedan?.07f:.028f);
            var windows=Ring(belt,cabin,front,back,.09f);
            var header=Ring(roofY,cabin-.065f,topFront,topBack,.09f);
            for(int i=1;i<8;i+=2)
            {
                int j=(i+1)%8;
                Face(windows[i],windows[j],header[j],header[i],body);
            }
            Pane(windows[0],windows[1],header[1],header[0],true);
            if(kind!=Van)Pane(windows[4],windows[5],header[5],header[4]);
            else Face(windows[4],windows[5],header[5],header[4],body);
            var roof=Ring(h,cabin-.115f,topFront+.065f,topBack-.065f);
            if(mini)
            {
                var crown=Ring(h-.055f,cabin-.065f,topFront+.035f,topBack-.035f);
                Band(header,crown,paint);Band(crown,roof,paint);
            }
            else Band(header,roof,kind==Taxi?Steel:paint);
            Lid(roof,kind==Taxi?Chrome:paint);
            if(kind==Taxi)
            {
                Trim(0,h+.019f,0,.54f,.038f,.29f,Rubber);
                Trim(0,h+.117f,0,.49f,.16f,.23f,Lamp);
            }

            foreach(int s in new[]{-1,1})
            {
                // Vertical posts stay at the same station even where the roof is shorter.
                Vector3 Lower(float z)=>new(s*cabin,belt,z);
                Vector3 Upper(float z)=>new(s*(cabin-.065f),roofY,z);
                float start=front+.09f,end=back-.09f;
                float split=mini?start+1.32f:sedan?.085f:front+1.47f;
                void Window(float z0,float z1,float r0,float r1)
                {
                    if(s>0)Pane(Lower(z0),Lower(z1),Upper(r1),Upper(r0));
                    else Pane(Lower(z1),Lower(z0),Upper(r0),Upper(r1));
                }
                Window(start,split,topFront+.09f,split);
                if(kind==Van)
                {
                    if(s>0)Face(Lower(split),Lower(end),Upper(topBack-.09f),Upper(split),body);
                    else Face(Lower(end),Lower(split),Upper(split),Upper(topBack-.09f),body);
                }
                else
                {
                    int count=mini?5:1;
                    float pitch=(end-split)/count;
                    for(int i=0;i<count;i++)
                    {
                        float z=split+i*pitch;
                        Window(z,z+pitch,z,i==count-1?topBack-.09f:z+pitch);
                    }
                }
                Trim(s*(w-.016f),belt-.014f,(start+end)/2,.035f,.03f,end-start,Steel);
                Trim(s*w,.45f,0,.023f,.056f,2*l-.31f,sedan?Shadow:Rubber);
                Trim(s*w,belt-.18f,-l+.38f,.025f,.047f,.14f,Amber);
                if(!mini || s>0)
                {
                    float low=mini?.9f:.49f;
                    Trim(s*w,(belt+low)/2,split,.013f,belt-low,.016f,body.Darkened(.54f));
                    Trim(s*w,belt-.13f,split-.2f,.034f,.047f,.18f,Steel);
                }
                if(sedan)
                {
                    Trim(s*w,belt-.13f,1.01f,.034f,.047f,.18f,Steel);
                    Trim(s*w,.67f,-.94f,.013f,.37f,.014f,body.Darkened(.5f));
                    Trim(s*w,.785f,1.14f,.013f,.14f,.014f,body.Darkened(.5f));
                }
                float mirror=front+(sedan?.59f:.42f);
                Trim(s*w,belt+.055f,mirror,.25f,.047f,.075f,Rubber);
                Trim(s*(w+.12f),belt+.12f,mirror,.17f,sedan?.125f:.245f,.13f,Rubber);
                Trim(s*(w+.12f),belt+.12f,mirror+.068f,.14f,sedan?.096f:.21f,.013f,Steel);
                if(sedan)Trim(s*(w+.12f),belt+.145f,mirror-.045f,.17f,.076f,.08f,paint);
            }
        }

        private void Lights()
        {
            float y=belt-.207f;
            float grille=2*w-1.12f;
            Trim(0,y,-l,grille,.202f,.029f,Rubber);
            for(int i=-1;i<=1;i++)Trim(0,y+i*.054f,-l-.018f,grille-.04f,.016f,.013f,kind==Taxi?Chrome:Steel);
            Trim(0,y,-l-.033f,.112f,.095f,.023f,Chrome);
            Trim(0,.455f,-l,.95f,.19f,.055f,Rubber);
            Trim(0,.385f,l,2*w-.23f,.117f,.08f,Shadow);
            if(sedan)
            {
                Trim(0,belt+.043f,1.623f,.413f,.038f,.073f,Tail);
                Trim(0,.756f,l,.852f,.035f,.037f,kind==Taxi?Chrome:Shadow);
                Trim(0,.744f,l+.024f,.091f,.068f,.021f,Chrome);
            }
            else Trim(0,.755f,l,.62f,.038f,.046f,Steel);
            foreach(int s in new[]{-1,1})
            {
                // Recessed twin headlamps, amber corner indicators and lower fog lamps.
                Trim(s*(w-.333f),y,-l,.431f,.196f,.04f,Rubber);
                Trim(s*(w-.333f),y-.066f,-l-.021f,.411f,.022f,.014f,Steel);
                Trim(s*(w-.443f),y+.012f,-l-.023f,.153f,.108f,.018f,Lamp);
                Trim(s*(w-.285f),y+.012f,-l-.023f,.138f,.108f,.018f,Chrome);
                Trim(s*(w-.17f),y+.012f,-l-.023f,.061f,.107f,.018f,Amber);
                Trim(s*(w-.262f),.466f,-l,.258f,.108f,.035f,Shadow);
                Trim(s*(w-.25f),.467f,-l-.021f,.121f,.055f,.016f,Lamp);
                float x=s*(w-(sedan?.299f:.216f)),width=sedan?.359f:.192f;
                float height=sedan?.178f:.412f;
                Trim(x,y,l,width+.018f,height+.019f,.037f,Rubber);
                Trim(x,y,l+.021f,width,height,.02f,Tail);
                Trim(x,y+.012f,l+.035f,width*.67f,.043f,.012f,Chrome);
                if(!sedan)Trim(x,y+.137f,l+.035f,width,.068f,.012f,Amber);
                Trim(s*(w-.29f),.405f,l+.045f,.148f,.037f,.015f,Tail);
            }
            foreach(int end in new[]{-1,1})
            {
                float plateY=end<0?.535f:.625f;
                Trim(0,plateY,end*(l+.032f),.52f,.155f,.044f,Rubber);
                Trim(0,plateY,end*(l+.055f),.49f,.127f,.01f,end<0?new("d5d6ca"):new("efa520"));
            }
        }

        private void MinibusTrim()
        {
            Trim(0,2.375f,-l+.384f,1.48f,.268f,.185f,Rubber);
            Trim(0,2.15f,l-.09f,.406f,.267f,.12f,Rubber);
            Trim(0,1.063f,l,1.45f,.096f,.027f,paint);
            Trim(0,h+.054f,.88f,1.23f,.12f,1.72f,body);
            for(int i=0;i<9;i++)Trim(0,h+.12f,.39f+i*.123f,.98f,.025f,.053f,Steel);
            Trim(0,.834f,-l,1.14f,.085f,.024f,paint);
            Trim(0,2.38f,l-.07f,.52f,.065f,.093f,Tail);
            foreach(int s in new[]{-1,1})
            {
                Trim(s*w,1.072f,0,.026f,.095f,2*l-.24f,paint);
                Trim(s*w,.536f,0,.026f,.085f,2*l-.24f,paint);
                Trim(s*w,.984f,0,.022f,.023f,2*l-.24f,paint);
                Trim(s*(w-.24f),2.45f,-l+.42f,.124f,.055f,.073f,Amber);
                for(int i=0;i<4;i++)Trim(s*w,.687f+i*.056f,l-.56f,.02f,.026f,.58f,Shadow);
            }
            // Folding kerbside doors between the front axle and first passenger window.
            Trim(-w,1.348f,-1.11f,.054f,1.86f,.918f,Rubber);
            foreach(float z in new[]{-1.33f,-.89f})
            {
                Trim(-w-.028f,1.33f,z,.025f,1.74f,.406f,body);
                float x=-w-.045f;
                Pane(new(x,.711f,z+.186f),new(x,.711f,z-.186f),new(x,2.185f,z-.186f),new(x,2.185f,z+.186f));
                Trim(x-.017f,1.105f,z,.019f,.036f,.36f,Steel);
            }
            Trim(-w-.042f,.436f,-1.11f,.102f,.05f,.91f,Steel);
        }

        private void VanTrim()
        {
            // Rear door joint follows the taper above the waist.
            Trim(0,.867f,l,.018f,.316f,.021f,Shadow);
            Vector3 Rear(float x,float y)=>new(x,y,l-.046f-.05f*(y-belt)/(h-.095f-belt));
            void RearPanel(float x,float width,float from,float to,Color color)=>
                Face(Rear(x+width/2,from),Rear(x-width/2,from),Rear(x-width/2,to),Rear(x+width/2,to),color);
            RearPanel(0,.019f,belt,2.12f,Shadow);
            Face(new(.009f,belt-.085f,l+.01f),new(-.009f,belt-.085f,l+.01f),
                Rear(-.009f,belt),Rear(.009f,belt),Shadow);
            Trim(.115f,.963f,l+.018f,.174f,.057f,.042f,Rubber);
            Trim(0,h-.098f,l-.092f,.422f,.063f,.065f,Tail);
            for(int i=0;i<4;i++)Trim((2*i-3)*.202f,h+.009f,.42f,.051f,.024f,3.79f,body.Darkened(.14f));
            foreach(int s in new[]{-1,1})
            {
                Trim(s*w,.736f,0,.023f,.079f,2*l-.32f,Rubber);
                Trim(s*w,1.007f,1.036f,.026f,.044f,2.65f,Steel);
                Trim(s*w,.89f,-.75f,.037f,.064f,.148f,Rubber);
                Trim(s*w,.784f,.62f,.017f,.517f,.017f,body.Darkened(.55f));
                Color seam=body.Darkened(.34f);
                RearPanel(s*.69f,.016f,belt,2.015f,seam);
                RearPanel(s*.355f,.681f,2.015f,2.031f,seam);
                RearPanel(s*.36f,.475f,1.44f,1.522f,new("de7220"));
                RearPanel(s*.36f,.475f,1.555f,1.589f,body.Lightened(.35f));
                foreach(float y in new[]{1.23f,1.873f})
                    Trim(s*.714f,y,l-.065f,.14f,.075f,.085f,Steel);
                // Side door seam and delivery stripes conform to the raked sheet metal.
                Vector3 Panel(float y,float z)=>new(s*(w-.02f-.065f*(y-belt)/(h-.095f-belt)),y,z);
                void Mark(float z,float lean,float span,float bottom,float top,Color color)
                {
                    var a=Panel(bottom,z);var b=Panel(top,z+lean);
                    var offset=Vector3.Back*span;
                    if(s<0)Face(a,b,b+offset,a+offset,color);
                    else Face(a,a+offset,b+offset,b,color);
                }
                Mark(-.915f,0,.017f,belt,2.01f,body.Darkened(.55f));
                Mark(.615f,0,.017f,belt,2.01f,body.Darkened(.55f));
                Mark(-.915f,0,1.547f,2.01f,2.028f,body.Darkened(.55f));
                Color stripe=paint.B>.6f?new("225782"):new("bbcbd2");
                Mark(-.524f,.32f,.206f,1.276f,1.846f,stripe);
                Mark(-.231f,.32f,.206f,1.276f,1.846f,new("e87a27"));
                Mark(.062f,.32f,1.535f,1.276f,1.846f,stripe);
            }
        }

        // The player bus also uses this GLB. Fit these details to traffic instances only.
        private void BusTrim()
        {
            void Screen(float z,float low,float high,bool wipers=false)=>
                Pane(new(-1.09f,low,z),new(1.09f,low,z),new(1.09f,high,z),new(-1.09f,high,z),wipers);
            Screen(-5.214f,2.79f,3.895f);
            Screen(-5.208f,1.44f,2.337f,true);
            Pane(new(1.09f,2.79f,5.214f),new(-1.09f,2.79f,5.214f),new(-1.09f,3.895f,5.214f),new(1.09f,3.895f,5.214f));
            Pane(new(1.09f,1.44f,5.208f),new(-1.09f,1.44f,5.208f),new(-1.09f,2.337f,5.208f),new(1.09f,2.337f,5.208f));
            foreach(float door in new[]{-4.2f,-.45f})
            foreach(float z in new[]{door-.28f,door+.28f})
                Pane(new(-1.355f,.886f,z+.236f),new(-1.355f,.886f,z-.236f),
                    new(-1.355f,2.217f,z-.236f),new(-1.355f,2.217f,z+.236f));
            Trim(0,1.027f,-5.352f,1.312f,.205f,.028f,Rubber);
            for(int i=0;i<3;i++)Trim(0,.973f+i*.054f,-5.372f,1.25f,.019f,.016f,Steel);
            Trim(0,.55f,5.373f,.53f,.144f,.049f,Amber);
            Trim(0,4.024f,5.348f,.59f,.069f,.058f,Tail);
            foreach(int s in new[]{-1,1})
            {
                Trim(s*.93f,.99f,-5.36f,.396f,.224f,.026f,Rubber);
                Trim(s*.862f,1,-5.382f,.183f,.128f,.023f,Lamp);
                Trim(s*1.047f,1,-5.382f,.121f,.128f,.023f,Amber);
                Trim(s*1.05f,1.16f,5.374f,.115f,.067f,.025f,Chrome);
                Trim(s*1.05f,1.255f,5.374f,.115f,.079f,.025f,Amber);
                Trim(s*.979f,4.115f,-5.35f,.141f,.06f,.036f,Amber);
                for(int i=0;i<6;i++)Trim(s*1.254f,.831f+i*.081f,4.746f,.033f,.038f,.686f,Shadow);
                // Keep the two entrances clear on the left.
                float[] posts=[-5,-3.8f,-2.3f,-.8f,.7f,2.2f,3.7f,5];
                for(int i=1;i<posts.Length;i++)
                {
                    float a=posts[i-1]+.04f,b=posts[i]-.04f,x=s*1.234f;
                    if(s<0)(a,b)=(b,a);
                    Pane(new(x,2.89f,a),new(x,2.89f,b),new(x,3.9f,b),new(x,3.9f,a));
                    if(s<0)
                    {
                        if(i==1)continue;
                        if(i==2)b=-3.58f;
                        if(i==3)a=-1.07f;
                        if(i==4)b=.17f;
                    }
                    Pane(new(x,1.44f,a),new(x,1.44f,b),new(x,2.34f,b),new(x,2.34f,a));
                }
            }
        }

        private void Wheels()
        {
            bool bus=kind==DoubleDecker;
            float radius=sedan?.335f:mini?.425f:bus?.54f:.385f;
            float axle=l*(sedan?.61f:mini?.577f:.62f);
            float[] stations=bus?[-3,2.5f,3.85f]:[-axle,axle];
            foreach(int side in new[]{-1,1})
            foreach(float z in stations)
            {
                const int steps=24;
                Vector3 Point(int step,float r,float offset)
                {
                    float angle=side*step*Mathf.Tau/steps;
                    return new(side*(w+offset), (bus?.55f:radius)+Mathf.Cos(angle)*r,z+Mathf.Sin(angle)*r);
                }
                for(int i=0;i<steps;i++)
                {
                    void RingSegment(float outer,float x,float inner,float y,Color color)=>
                        Face(Point(i+1,outer,x),Point(i,outer,x),Point(i,inner,y),Point(i+1,inner,y),color);
                    if(!bus)
                    {
                        RingSegment(radius,-.17f,radius,.025f,Rubber);
                        RingSegment(radius,.025f,radius*.89f,.046f,new("24272b"));
                        RingSegment(radius*.89f,.046f,radius*.60f,.046f,Rubber);
                        if(i<6 || i>=18)
                        {
                            RingSegment(radius+.059f,.012f,radius+.03f,.034f,body.Darkened(.25f));
                            RingSegment(radius+.03f,.034f,radius,.028f,Shadow);
                        }
                    }
                    float hub=bus?.119f:.049f;
                    RingSegment(radius*.63f,hub,radius*.54f,hub+.006f,Steel);
                    bool spoke=kind switch {Car=>i%4 is 1 or 2,Taxi=>i%2==0,_=>i%3!=0};
                    RingSegment(radius*.54f,hub+.006f,radius*.285f,hub+.014f,spoke?Chrome:Rubber);
                    RingSegment(radius*.285f,hub+.014f,radius*.20f,hub+.022f,Shadow);
                    RingSegment(radius*.20f,hub+.022f,0,hub+.022f,Steel);
                }
            }
        }
    }
}
