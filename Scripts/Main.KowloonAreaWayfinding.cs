using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

public partial class Main
{
    // Explain missing game connections in the HUD, separate from physical road signs.
    internal string? NearbyMapLimit()
    {
        var p=Bus.GlobalPosition;
        if(OnAustinSurfaceApproach(p,-Bus.GlobalBasis.Z))
            return "No crossing east from Nga Cheung Road";
        if(p.DistanceSquaredTo(new(5474,0,-3999))<105*105)
            return "No westbound exit: use Shun Ching Street";
        if(p.DistanceSquaredTo(new(2237,0,-6121))<110*110)
            return "No bus link at Shatin Pass (5.5 t limit)";
        return null;
    }

    private bool OnAustinSurfaceApproach(Vector3 position,Vector3 heading)
    {
        if(!_harbourRoadIndex.TryGetValue("TD_105591",out int index))return false;
        var road=HarbourRoads[index];
        var end=road.Points[^1];
        var along=(end-road.Points[0]).Slide(Vector3.Up).Normalized();
        var delta=end-position;
        return Mathf.Abs(delta.Y)<1 && along.Dot(heading)>.65f && along.Dot(delta) is >=-2 and <=75 &&
            Mathf.Abs(along.Cross(Vector3.Up).Dot(delta))<road.Width/2;
    }

    private void CheckAustinSurfaceWarning()
    {
        var surface=SourcePath("TD_105591");
        var east=(surface[^1]-surface[0]).Normalized();
        var approach=surface[^10];
        var ramp=SourcePath("-TD_260907");
        if(!OnAustinSurfaceApproach(approach,east) || OnAustinSurfaceApproach(approach,-east) ||
            OnAustinSurfaceApproach(approach+Vector3.Down*6.2f,east) || OnAustinSurfaceApproach(surface[0],east) ||
            ramp.Exists(point=>OnAustinSurfaceApproach(point,east) || OnAustinSurfaceApproach(point,-east)))
            throw new InvalidOperationException("Austin Road West warning must only appear on the eastbound surface approach");
    }

    // From each sign to the eyes of a driver on the way to it, as wide as the sign.
    private readonly List<(Vector3 From,Vector3 To,float Width)> _signSights=new();

    // The signs beside district roads, with their widths.
    private readonly List<(Node3D Sign,float Width)> _districtSigns=new();

    // None of them may have a post on a road, or its board over one.
    private void CheckDirectionSigns()
    {
        var faults=_districtSigns.Where(row=>new[]{-.5f,-.36f,0,.36f,.5f}.Any(part=>Paved(row.Sign.Transform*new Vector3(part*row.Width,0,0))))
            .Select(row=>row.Sign.Name.ToString()).ToArray();
        if(faults.Length>0)throw new InvalidOperationException($"{faults.Length} direction signs stand over a road: {string.Join(", ",faults)}");
        GD.Print($"ANTILA_DIRECTION_SIGNS_OK: {_districtSigns.Count} signs beside district roads, clear of every road");
    }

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
            AddSign("AustinForkAdvance","-TD_105631",40,-10,5.7f,false,
                ("↖ 連翔道（北）","↖ Lin Cheung Road (N)"),("↑ 柯士甸道西","↑ Austin Road West"));
            AddAustinForkSign();
        }
        if(_kowloonAreaUnderpassIds.Contains("TD_260969"))
            AddSign("LinCheungNorthExit","-TD_260974",151,-10,4.7f,false,
                ("連翔道（北）","Lin Cheung Road (N)"));
        if(_kowloonAreaDeckIds.Contains("TD_101784"))
            AddSign("ShunLeeWestApproach","-TD_101949",53,-7.5f,5.4f,false,
                ("新清水灣道","New Clear Water Bay Road"));
        if(_kowloonAreaDeckIds.Contains("TD_101781"))
            AddSign("ShunLeeEastApproach","-TD_100343",670,-9,3.5f,true,("順利","Shun Lee"));

        if(_soUkTaiPoDeckIds.Contains("TD_106855"))
            AddSign("NamCheongCrest","TD_107148",18,-8,4.6f,true,("南昌街","Nam Cheong Street"));
        if(HasShaTinDrive)
        {
            AddSign("LionRockNorth","-TD_107772",97,-9,5.8f,true,("獅子山隧道","Lion Rock Tunnel"),("大圍","Tai Wai"));
            AddSign("LionRockSouth","-TD_164284",24,-10,5.8f,true,("獅子山隧道","Lion Rock Tunnel"),("九龍","Kowloon"));
            AddSign("TaiWaiApproach","-TD_58562",183,10,5.4f,false,("車公廟路","Che Kung Miu Road"));
        }

        if(HasSunTinWaiDrive)
        {
            AddSign("StationTurn","TD_58101",60,-9,5.8f,true,("↖ 大圍站巴士總站","↖ Tai Wai Station"));
            AddSign("TempleApproach","TD_260532",165,-9,5.4f,false,("車公廟","Che Kung Temple"));
            AddSign("ChunShekTurn","TD_260532",305,-9,5.7f,true,("↗ 秦石邨","↗ Chun Shek Estate"),("↗ 新田圍","↗ Sun Tin Wai"));
            AddSign("EstateApproach","TD_59043",145,-9,5.4f,true,("新田圍","Sun Tin Wai"));
            AddSign("TerminusTurn","-TD_56804",245,-10,5.6f,false,("↖ 新田圍巴士總站","↖ Sun Tin Wai Bus Terminus"));
            AddSign("EstateExit","TD_58098",95,-9,5.4f,true,("大圍","Tai Wai"));
            AddSign("ChunShekReturn","TD_59966",45,-9,5.4f,true,("↖ 大圍","↖ Tai Wai"));
            AddSign("TunnelReturn","TD_59920",220,-9,5.6f,true,("↖ 獅子山隧道","↖ Lion Rock Tunnel"),("↗ 大圍站","↗ Tai Wai Station"));
        }

        if(HasShaTinDistrict)
        {
            AddSign("TownPlaza","TD_61929",74,-7,5.1f,true,("沙田市中心","Sha Tin Centre"),("大圍","Tai Wai"));
            AddSign("FoTanApproach","TD_61558",50,-7,5.1f,true,("沙田圍","Sha Tin Wai"));
            AddSign("ChakCheung","TD_62486",52,-7,5.1f,true,("科學園","Science Park"));
            AddSign("SaiShaEast","TD_61640",86,-7,5.1f,true,("烏溪沙","Wu Kai Sha"));
            AddSign("TaiChungKiuNorth","TD_61897",420,-7,5.1f,true,("沙田市中心","Sha Tin Centre"));
            AddSign("TaiChungKiuSouth","TD_61168",210,-7,5.1f,true,("沙田圍","Sha Tin Wai"));
            AddSign("TaiPoRoadNorth","TD_62848",292,-7,5.1f,true,("火炭","Fo Tan"));
            AddSign("ScienceParkNorth","TD_61234",116,-7,5.1f,false,("香港科學園","Science Park"));
            AddSign("UniversityReturn","TD_61232",134,-7,5.1f,true,("大學站","University Station"));
            AddSign("HengOn","TD_60618",242,-7,5.1f,true,("大水坑","Tai Shui Hang"),("石門","Shek Mun"));
            AddSign("MaOnShanRoadSouth","TD_62881",270,-7,5.1f,true,("石門","Shek Mun"));
            AddSign("MaOnShanRoadNorth","TD_60815",332,-7,5.1f,true,("馬鞍山","Ma On Shan"));
            AddSign("WuKaiShaApproach","TD_60964",292,-7,5.1f,true,("烏溪沙","Wu Kai Sha"));
        }

        if(HasSaiKung)
        {
            AddSign("PoYapEast","TD_100649",84,-6.6f,5.1f,true,("坑口","Hang Hau"));
            AddSign("ChiuShunNorth","TD_100936",129,-7,5.1f,true,("坑口","Hang Hau"));
            AddSign("SheungNingNorth","TD_100300",85,-6.6f,5.1f,true,("寶琳","Po Lam"));
            AddSign("PoNingEast","TD_101871",46,-7,5.1f,true,("坑口","Hang Hau"));
            AddSign("PoShunSouth","TD_101838",51,-6.6f,5.5f,true,("跨灣連接路","Cross Bay Link"),("日出康城","LOHAS Park"));
            AddSign("WanPoNorth","TD_149354",128,-7,5.1f,true,("將軍澳","Tseung Kwan O"),("坑口","Hang Hau"));
            AddSign("PoHongNorth","TD_100733",50,-6.6f,5.1f,true,("翠林","Tsui Lam"),("秀茂坪","Sau Mau Ping"));
            AddSign("PoLamRoadEast","TD_101969",192,-7,5.1f,true,("將軍澳","Tseung Kwan O"));
            AddSign("SauMauPingEast","TD_100358",88,-7,5.1f,true,("將軍澳","Tseung Kwan O"),("寶琳","Po Lam"));

            AddSign("SaiShaTurn","TD_275966",560,-7,5.6f,true,("↖ 馬鞍山","↖ Ma On Shan"),("↑ 北潭涌","↑ Pak Tam Chung"));
            AddSign("SaiKungRoundabout","TD_60481",170,-7,5.6f,true,("↖ 北潭涌","↖ Pak Tam Chung"),("↑ 西貢市中心","↑ Sai Kung Town"));
            AddSign("MaOnShanApproach","TD_60496",460,-7,5.1f,true,("馬鞍山","Ma On Shan"));
            AddSign("SaiKungLeaving","TD_60964",110,-7,5.1f,true,("西貢","Sai Kung"));
            AddSign("NganYingTurn","TD_101408",27,-7,5.6f,true,("↖ 清水灣","↖ Clear Water Bay"),("↗ 彩虹","↗ Choi Hung"));
            AddSign("HkustTurn","TD_101597",900,-7,5.7f,true,("↗ 香港科技大學","↗ HKUST"),("↑ 彩虹","↑ Choi Hung"));
            AddSign("TaiAuMunTurn","-TD_100807",215,-7,5.6f,true,("↗ 清水灣","↗ Clear Water Bay"));
            AddSign("WongShekTurn","-TD_61852",350,-7,5.7f,true,("↖ 黃石","↖ Wong Shek"),("↑ 萬宜水庫","↑ High Island Reservoir"));
            AddSign("PakTamChungReturn","TD_61710",650,-7,5.7f,true,("↖ 萬宜水庫","↖ High Island Reservoir"),("↗ 西貢","↗ Sai Kung"));
            AddSign("HiramsFork","TD_101300",450,-7,6.2f,true,("↖ 彩虹","↖ Choi Hung"),("↑ 清水灣","↑ Clear Water Bay"));
            AddSign("SaiKungFork","TD_100847",245,-7,5.6f,true,("↖ 西貢","↖ Sai Kung"),("↑ 清水灣","↑ Clear Water Bay"));
            AddSign("ChoiHungWest","TD_101307",110,-7,5.1f,true,("彩虹","Choi Hung"));
            AddSign("SaiKungEast","TD_101302",150,-7,5.6f,true,("西貢","Sai Kung"),("清水灣","Clear Water Bay"));
            AddSign("PakShaWan","TD_276403",100,-7,5.4f,true,("白沙灣","Pak Sha Wan"),("西貢","Sai Kung"));
        }

        if(HasTaiPo)
        {
            AddSign("TaiPoNorth","TD_60924",350,-7,5.1f,true,("大埔","Tai Po"));
            AddSign("TaiPoSciencePark","TD_61734",700,-7,5.6f,true,("↖ 香港科學園","↖ Science Park"),("↑ 沙田","↑ Sha Tin"));
            AddSign("TaiPoTaiWoEast","TD_58780",200,-7,5.1f,true,("大美督","Tai Mei Tuk"));
            AddSign("TaiMeiTukEast","TD_58919",300,-7,5.1f,true,("大美督","Tai Mei Tuk"));
            AddSign("TaiPoWest","TD_58304",300,-7,5.1f,true,("大埔","Tai Po"));
            AddSign("BridesPool","TD_61220",100,-7,5.6f,true,("↗ 大美督","↗ Tai Mei Tuk"),("↑ 新娘潭","↑ Bride's Pool"));
            AddSign("TaiWoNorth","-TD_60197",300,-7,5.1f,true,("林村","Lam Tsuen"),("粉嶺","Fanling"));
            AddSign("TaiWoSouth","TD_60197",300,-7,5.1f,true,("太和","Tai Wo"),("大埔","Tai Po"));
            AddSign("FanlingNorth","TD_59714",400,-7,5.1f,true,("粉嶺","Fanling"));
            AddSign("FanlingSouth","TD_57101",400,-7,5.1f,true,("大埔","Tai Po"),("沙田","Sha Tin"));
        }

        if(HasHongKongIsland)
        {
            AddSign("VictoriaRoad","TD_3781",383,-7,5.4f,true,("薄扶林","Pok Fu Lam"),("香港仔","Aberdeen"));
            AddSign("PokFuLamNorth","TD_2195",83,-7,5.4f,true,("堅尼地城","Kennedy Town"));
            AddSign("AberdeenEast","TD_2184",235,-7,5.4f,true,("香港仔","Aberdeen"),("黃竹坑","Wong Chuk Hang"));
            AddSign("WongChukHang","TD_493",231,-7,5.6f,true,("香港仔隧道","Aberdeen Tunnel"));
            AddSign("ApLeiChau","TD_2898",127,-7,5.1f,true,("鴨脷洲","Ap Lei Chau"));
            AddSign("PeakWest","TD_2206",407,-7,5.1f,true,("山頂","The Peak"));
            AddSign("StanleyEast","TD_4501",931,-7,5.1f,true,("赤柱","Stanley"));
            AddSign("RepulseBayWest","-TD_4501",223,-7,5.4f,true,("淺水灣","Repulse Bay"));
            AddSign("TaiTamSouth","TD_4858",995,-7,5.1f,true,("大潭","Tai Tam"),("石澳","Shek O"));
            AddSign("ShekOSouth","TD_4357",687,-7,5.1f,true,("石澳","Shek O"));
            AddSign("ChaiWanNorth","TD_4375",943,-7,5.1f,true,("柴灣","Chai Wan"));
            AddSign("ChaiWanEast","TD_2201",47,-7,5.1f,true,("柴灣","Chai Wan"),("小西灣","Siu Sai Wan"));
        }

        if(HasTsuenWanDistrict)
        {
            AddSign("RouteTwiskNorth","TD_57708",175,-7,5.1f,true,("大帽山","Tai Mo Shan"),("石崗","Shek Kong"));
            AddSign("RouteTwiskSouth","TD_92930",725,-7,5.1f,true,("荃灣","Tsuen Wan"));
            AddSign("TaiLamNorth","TD_108996",268,-7,5.1f,true,("大欖隧道","Tai Lam Tunnel"),("八鄉","Pat Heung"));
            AddSign("TaiLamSouth","TD_93698",310,-7,5.1f,true,("汀九","Ting Kau"),("荃灣","Tsuen Wan"));
            AddSign("TsingLungTauWest","TD_110708",390,-7,5.1f,true,("大欖","Tai Lam"),("屯門","Tuen Mun"));
            AddSign("TuenMunRoadEast","TD_279257",545,-7,5.1f,true,("荃灣","Tsuen Wan"),("九龍","Kowloon"));
            AddSign("TingKauWest","TD_93208",330,-7,5.1f,true,("汀九","Ting Kau"),("深井","Sham Tseng"));
            AddSign("ShamTsengWest","TD_110608",390,-7,5.1f,true,("青龍頭","Tsing Lung Tau"));
            AddSign("SunnyBayEast","TD_9851",330,-7,5.1f,true,("青嶼幹線","Lantau Link"),("九龍","Kowloon"));
            AddSign("LantauLinkEast","TD_9143",330,-7,5.1f,true,("青馬大橋","Tsing Ma Bridge"),("青衣","Tsing Yi"));
            AddSign("LantauLinkWest","TD_92944",150,-7,5.1f,true,("青馬大橋","Tsing Ma Bridge"),("大嶼山","Lantau"));
            AddSign("SunnyBayExit","TD_9183",110,-7,5.1f,true,("↖ 欣澳","↖ Sunny Bay"));
            AddSign("SunnyBayWest","TD_9215",210,-7,5.1f,true,("欣澳","Sunny Bay"));
            AddSign("MaWanNorth","TD_9476",275,-7,5.1f,true,("青嶼幹線","Lantau Link"));
        }

        if(HasTuenMun)
        {
            AddSign("TuenMunWest","TD_279250",260,-7,5.1f,true,("屯門","Tuen Mun"),("元朗","Yuen Long"));
            AddSign("TuenMunEast","TD_279251",160,-7,5.1f,true,("荃灣","Tsuen Wan"),("九龍","Kowloon"));
            AddSign("YuenLongEast","TD_97263",220,-7,5.1f,true,("元朗","Yuen Long"));
            AddSign("YuenLongWest","TD_97262",400,-7,5.1f,true,("屯門","Tuen Mun"),("九龍","Kowloon"));
            AddSign("HungShuiKiuNorth","TD_96324",110,-7,5.1f,true,("洪水橋","Hung Shui Kiu"),("元朗","Yuen Long"));
            AddSign("LamTeiSouth","TD_94948",160,-7,5.1f,true,("藍地","Lam Tei"),("屯門","Tuen Mun"));
            AddSign("CastlePeakBayEast","TD_94669",140,-7,5.1f,true,("掃管笏","So Kwun Wat"),("大欖","Tai Lam"));
            AddSign("CastlePeakBayWest","TD_275524",140,-7,5.1f,true,("屯門","Tuen Mun"));
            AddSign("TunnelSouth","TD_276986",250,-7,5.1f,true,("赤鱲角","Chek Lap Kok"),("機場","Airport"));
            AddSign("LungKwuTanNorth","-TD_94775",500,-7,5.1f,true,("龍鼓灘","Lung Kwu Tan"));
            AddSign("LungKwuTanSouth","TD_94775",500,-7,5.1f,true,("屯門","Tuen Mun"));
        }

        void AddSign(string name,string sourceId,float station,float offset,float width,bool district,
            params (string Chinese,string English)[] destinations)
        {
            string id=sourceId.TrimStart('-');
            // The offsets are for a road of 7.4 m. A sign keeps its distance from the edge of a wider one.
            bool ofDistrict=_districtSpeeds.ContainsKey(id);
            if(ofDistrict)offset-=Mathf.Max(0,HarbourRoads[_harbourRoadIndex[id]].Width/2-3.7f);
            var sign=Anchor(name,sourceId,station,offset);
            if(ofDistrict)_districtSigns.Add((sign,width));
            _signSights.Add((sign.Position,sign.Transform*new Vector3(-1.7f-offset,0,35),width));
            // Two 0.51 m lines per destination, with separate space for the
            // through arrow so it clears descenders in names such as Hang Hau.
            const float middle=3.55f,rowHeight=1.25f,face=.075f;
            bool straight=name!="AustinForkAdvance" && !destinations[0].Chinese.StartsWith("↖") &&
                !destinations[0].Chinese.StartsWith("↗");
            float height=destinations.Length*rowHeight+(straight?.69f:.16f);
            float postHeight=middle-height*.5f+.06f;
            float ground=_sunTinWaiRoads.Contains(id) || ofDistrict?
                ShaTinGroundHeight(new(sign.Position.X,sign.Position.Z))-sign.Position.Y:name switch
            {
                "LionRockNorth" or "LionRockSouth" or "TaiWaiApproach" =>
                    ShaTinGroundHeight(new(sign.Position.X,sign.Position.Z))-sign.Position.Y,
                "NamCheongCrest"=>-sign.Position.Y,
                _=>0
            };
            ground=Mathf.Min(0,ground);
            foreach(float side in new[]{-.36f,.36f})
                Box(sign,new(width*side,(postHeight+ground)*.5f,-.06f),new(.11f,postHeight-ground,.11f),"8c9595");
            Box(sign,new(0,middle,0),new(width,height,.12f),district?"eef3f5":"202b30");
            Box(sign,new(0,middle,.06f),new(width-.09f,height-.09f,.02f),district?"174687":"eff3f2");
            var color=new Color(district?"ffffff":"101820");
            for(int i=0;i<destinations.Length;i++)
            {
                var (chinese,english)=destinations[i];
                float row=middle+height*.5f-.08f-(i+.5f)*rowHeight;
                Caption(sign,chinese,new(0,row+.26f,face),width-.52f,color);
                Caption(sign,english,new(0,row-.26f,face),width-.52f,color);
            }
            if(straight)Caption(sign,"↑",new(0,middle-height*.5f+.36f,face),width-.52f,color);
        }

        void AddAustinForkSign()
        {
            // The eastbound approach turns left for Lin Cheung or continues along Austin.
            // The panel starts 4.59 m above the road and its brackets end at the 5.60 m ceiling.
            var sign=Anchor("AustinUnderpassFork","-TD_105608",33,0);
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
            Caption(sign,"連翔道（北）",new(-1.99f,5.24f,.075f),3.47f,ink,2);
            Caption(sign,"Lin Cheung Road (N)",new(-1.99f,4.84f,.075f),3.47f,ink,2);
            Caption(sign,"柯士甸道西",new(1.99f,5.24f,.075f),3.47f,ink,2);
            Caption(sign,"Austin Road West",new(1.99f,4.84f,.075f),3.47f,ink,2);
            Caption(sign,"↑",new(4.03f,5.04f,.075f),.65f,ink,2);
        }

        Node3D Anchor(string name,string sourceId,float station,float offset)
        {
            if(!WithTraffic(sourceId))throw new System.InvalidOperationException("Sign faces oncoming traffic: "+name);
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
