using Godot;

public partial class Main
{
    private void BuildKowloonAreaWayfinding()
    {
        if(!HasKowloonArea || BeforeKowloonGradeReview)return;

        var signs=new Node3D {Name="KowloonAreaWayfinding"};
        AddChild(signs);

        // Authored advance sign sites use TD centreline stations and leave the full carriageway clear.
        // LandsD gazetted street names supply the captions. TD's Road Users' Code uses blue
        // for district directions on these roads and white for local destinations.
        if(_kowloonAreaUnderpassIds.Contains("TD_260895"))
        {
            AddSign("AustinWestApproach","TD_260935",41,10,5f,false,
                ("柯士甸道西","Austin Road West"),("連翔道（北）","Lin Cheung Road (N)"));
            AddAustinForkSign();
        }
        if(_kowloonAreaUnderpassIds.Contains("TD_260969"))
            AddSign("LinCheungSouthApproach","TD_260974",32,-10,4.7f,false,
                ("柯士甸道西（東）","Austin Road West (E)"));
        if(_kowloonAreaDeckIds.Contains("TD_101784"))
            AddSign("ShunLeeEastApproach","TD_101949",53,-7.5f,3.5f,true,("順利","Shun Lee"));
        if(_kowloonAreaDeckIds.Contains("TD_101781"))
            AddSign("ShunLeeWestApproach","TD_99993",321,7.5f,5.4f,false,
                ("新清水灣道","New Clear Water Bay Road"));

        void AddSign(string name,string sourceId,float station,float offset,float width,bool district,
            params (string Chinese,string English)[] destinations)
        {
            var sign=Anchor(name,sourceId,station,offset);
            const float middle=3.55f,rowHeight=.89f,face=.075f;
            float height=destinations.Length*rowHeight+.48f;
            float postHeight=middle-height*.5f+.06f;
            foreach(float side in new[]{-.36f,.36f})
                Box(sign,new(width*side,postHeight*.5f,-.06f),new(.11f,postHeight,.11f),"8c9595");
            Box(sign,new(0,middle,0),new(width,height,.12f),district?"eef3f5":"202b30");
            Box(sign,new(0,middle,.06f),new(width-.09f,height-.09f,.02f),district?"174687":"eff3f2");
            var color=new Color(district?"ffffff":"101820");
            for(int i=0;i<destinations.Length;i++)
            {
                var (chinese,english)=destinations[i];
                float row=middle+height*.5f-(i+.5f)*rowHeight;
                Caption(sign,chinese,new(0,row+.2f,face),width-.52f,color);
                Caption(sign,english,new(0,row-.21f,face),width-.52f,color);
            }
            Caption(sign,"↑",new(0,middle-height*.5f+.28f,face),width-.52f,color);
        }

        void AddAustinForkSign()
        {
            // At 12 m beyond the fork TD_260895 is on the driver's left and TD_260983 on the right.
            // The panel starts 4.59 m above the road and its brackets end at the 5.60 m ceiling.
            var sign=Anchor("AustinUnderpassFork","TD_260898",22,0);
            var faceMaterial=new StandardMaterial3D {ShadingMode=BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor=new("e9efec")};
            var face=Box(sign,new(0,5.04f,0),new(9f,.90f,.12f),"e9efec");
            face.MaterialOverride=faceMaterial;
            face.Layers=2;
            foreach(float side in new[]{-3.45f,3.45f})
                Box(sign,new(side,5.545f,0),new(.11f,.11f,.12f),"626d70").Layers=2;
            Box(sign,new(0,5.04f,.064f),new(.03f,.73f,.012f),"626d70").Layers=2;
            var ink=new Color("101820");
            Caption(sign,"↖",new(-4.03f,5.04f,.075f),.65f,ink,2);
            Caption(sign,"柯士甸道西",new(-1.99f,5.24f,.075f),3.47f,ink,2);
            Caption(sign,"Austin Road West",new(-1.99f,4.84f,.075f),3.47f,ink,2);
            Caption(sign,"連翔道（北）",new(1.99f,5.24f,.075f),3.47f,ink,2);
            Caption(sign,"Lin Cheung Road (N)",new(1.99f,4.84f,.075f),3.47f,ink,2);
            Caption(sign,"↗",new(4.03f,5.04f,.075f),.65f,ink,2);
        }

        Node3D Anchor(string name,string sourceId,float station,float offset)
        {
            var path=new RoutePath();
            foreach(var point in SourcePath(sourceId))path.Add(point,0,sourceId);
            var sign=new Node3D {Name=name,Position=path.At(station,offset),
                Rotation=new(0,path.Heading(station),0)};
            signs.AddChild(sign);
            return sign;
        }

        void Caption(Node3D sign,string text,Vector3 at,float width,Color ink,uint layers=1)
        {
            const int fontSize=44;
            float textWidth=_font.GetStringSize(text,HorizontalAlignment.Left,-1,fontSize).X;
            float pixelSize=Mathf.Min(.0115f,width/Mathf.Max(1,textWidth));
            var caption=Label(sign,text,at,pixelSize,fontSize);
            caption.Modulate=ink;
            caption.Layers=layers;
        }
    }
}
