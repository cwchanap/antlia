using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

public partial class Main
{
    // What one district's review saves: the picker, the guided launches and their maps, then streets, signs, a tunnel and views.
    private sealed record DistrictReview(string Folder,(Key Key,string File,string Place)[] Starts,
        (string File,string Road,float Station)[] Streets,(string File,string Sign)[] Signs,
        (string File,string Approach,string[] Bore)? Tunnel,(string File,Vector3 Eye,Vector3 Aim)[] Views);

    private static readonly Dictionary<string,DistrictReview> DistrictReviews=new()
    {
        ["--hong-kong-island-review"]=new("hong-kong-island",
            new[]{(IslandKeys|Key.Key1,"kennedy-town","Kennedy Town"),(IslandKeys|Key.Key2,"north-point","North Point"),
                (IslandKeys|Key.Key3,"aberdeen","Aberdeen"),(IslandKeys|Key.Key4,"stanley","Stanley"),
                (IslandKeys|Key.Key5,"peak-road",""),(IslandKeys|Key.Key6,"shek-o","")},
            new[]{("victoria-road","TD_3781",460f),("ap-lei-chau-bridge","TD_2898",203),
                    ("tai-tam","TD_4375",110),("shek-o-road","TD_4357",682),("eastern-corridor","TD_5095",360),
                    ("lyndhurst-terrace","TD_3078",54),("stone-nullah-lane","TD_448",42),("clarence-terrace","TD_5661",33),
                    ("moreton-terrace","TD_4240",37),("theatre-lane","TD_3067",21),("lung-tat-path","TD_278005",22),
                    ("may-road","TD_5372",81),("aberdeen-ramp","TD_827",95),("canal-road","TD_111649",135),
                    ("moreton-flyover","TD_3604",128),("estoril-court","TD_2178",114),
                    ("lam-tin-interchange","TD_277112",108),("happy-valley-flyover","TD_4771",102)},
            new[]{("peak-sign","PeakWest"),("stanley-sign","StanleyEast"),("tai-tam-sign","TaiTamSouth"),
                    ("shek-o-sign","ShekOSouth"),("aberdeen-sign","WongChukHang"),("victoria-road-sign","VictoriaRoad")},
            ("aberdeen","TD_296950",new[]{"TD_1082"}),
            new (string,Vector3,Vector3)[]{
                ("hung-hing-road",new(1049,54,1213),new(1095,4,1261)),
                ("garden-road",new(-1195,50,1765),new(-1157,4,1728)),
                ("macdonnell-road",new(-1080,64,2166),new(-1089,27,2181)),
                ("repulse-drive",new(1940,54,6497),new(1947,27,6508)),
                ("fleming-road",new(231,30,1660),new(229,5,1742)),
                ("kennedy-road",new(-1459,64,2061),new(-1506,6,2033)),
                ("gloucester-road",new(530,49,1555),new(498,4,1587)),
                ("robinson-road",new(-2491,61,1504),new(-2491,24,1460)),
                ("chi-fu-road",new(-3631,144,3908),new(-3660,98,3950)),
                ("yau-ma-tei",new(-917,74,-1813),new(-819,7,-1885)),
                ("eastern-street",new(-2964,43,667),new(-2938,5,634)),
                ("quarry-bay-ramps",new(4394,60,667),new(4346,-4,647)),
                ("aberdeen-harbour",new(-2650,174,5370),new(-1100,25,5470)),
                ("western-waterfront",new(-5290,210,675),new(-4050,35,1340)),
                ("the-peak",new(-2420,475,2520),new(-840,58,870)),
                ("happy-valley",new(1620,298,3430),new(890,15,2270)),
                ("quarry-bay",new(3650,205,3),new(4860,25,740)),
                ("siu-sai-wan",new(8680,192,2790),new(7740,13,3290)),
                ("tai-tam-reservoir",new(5610,240,6120),new(4530,35,4980)),
                ("stanley-peninsula",new(3470,325,9060),new(4130,28,8090)),
                ("repulse-bay",new(2130,175,7180),new(2700,35,6470)),
                ("shek-o",new(7470,207,7160),new(8370,8,7130))
            }),
        ["--sha-tin-district-review"]=new("sha-tin-district",
            new[]{(Key.F5,"sha-tin-centre","Sha Tin Centre"),(Key.F6,"fo-tan","Fo Tan"),(Key.F7,"university","University Station"),
                (Key.F8,"ma-on-shan","Ma On Shan"),(Key.F9,"tai-wai","Tai Wai")},
            new[]{("town-bridge","TD_60560",120f),("tolo-crossing","TD_61208",245)},
            Array.Empty<(string,string)>(),
            ("bypass","TD_60599",new[]{"TD_62662","TD_62328"}),
            new (string,Vector3,Vector3)[]{
                ("shing-mun-river",new(1770,152,-9130),new(2220,0,-9675)),
                ("racecourse",new(2853,315,-10833),new(3538,0,-11542)),
                ("science-park",new(4510,146,-13630),new(4150,8,-14302)),
                ("ma-on-shan-waterfront",new(5480,154,-15010),new(6240,12,-14504))}),
        ["--sai-kung-review"]=new("sai-kung",
            new[]{(Key.F1,"tseung-kwan-o","Tseung Kwan O"),(Key.F2,"hang-hau","Hang Hau"),(Key.F3,"tiu-keng-leng","Tiu Keng Leng"),
                (Key.F4,"po-lam","Po Lam"),(Alt|Key.Key1,"sai-kung-town","Sai Kung Town"),(Alt|Key.Key2,"hkust","HKUST"),
                (Alt|Key.Key3,"pak-tam-chung","Pak Tam Chung"),(Alt|Key.Key4,"pak-sha-wan","Pak Sha Wan")},
            new[]{("cross-bay-deck","TD_278115",422f),("hill-road","TD_101969",265),
                ("po-yap-road","TD_100649",64),("sheung-ning-road","TD_100300",72),("kowloon-connection","TD_100358",68)},
            new[]{("po-ning-road","PoNingEast"),("sau-mau-ping-road","SauMauPingEast"),
                ("sai-sha-turn","SaiShaTurn"),("wong-shek-turn","WongShekTurn"),("hirams-fork","HiramsFork"),("hkust-turn","HkustTurn")},
            ("highway","TD_278108",new[]{"TD_278109"}),
            new (string,Vector3,Vector3)[]{
                ("tong-yin-street",new(8500,60,-832),new(8590,-2,-797)),
                ("cross-bay-link",new(9460,78,534),new(9275,10,240)),
                ("bridge-turn",new(9926,29,284),new(9960,0,327)),
                ("junk-bay",new(9800,237,1120),new(9000,18,-1150)),
                ("town-centre",new(9190,216,-711),new(9040,25,-1510)),
                ("hang-hau-centre",new(9875,185,-1980),new(9510,10,-2520)),
                ("po-lam-valley",new(7765,255,-3560),new(8750,12,-2970)),
                ("sai-kung-waterfront",new(10900,45,-9350),new(10350,8,-9800)),
                ("port-shelter",new(9900,260,-8900),new(11200,0,-10300)),
                ("hirams-highway",new(9180,55,-7620),new(8960,3,-7730)),
                ("hkust",new(9750,210,-4450),new(9250,95,-4800)),
                ("clear-water-bay-beach",new(12350,90,1150),new(11800,12,850)),
                ("clear-water-bay-peninsula",new(13100,380,1700),new(12100,72,-300)),
                ("tai-mong-tsai-road",new(11700,70,-10550),new(11150,5,-11000)),
                ("pak-tam-chung",new(15250,90,-11300),new(15600,3,-11700)),
                ("wong-shek",new(17150,60,-15420),new(16900,3,-15560)),
                ("high-island-reservoir",new(21000,220,-7200),new(20550,40,-7600)),
                ("fei-ngo-shan",new(4900,480,-7000),new(3400,0,-4300)),
                ("tseung-kwan-o-tunnel",new(7266,67,-2473),new(7308,61,-2501)),
                ("lam-tin-tunnel",new(8357,10,-204),new(8321,4,-239))}),
        ["--tai-po-review"]=new("tai-po",
            new[]{(Alt|Key.Key5,"tai-po-market","Tai Po Market"),(Alt|Key.Key6,"tai-mei-tuk","Tai Mei Tuk"),
                (Alt|Key.Key7,"tai-wo","Tai Wo"),(Alt|Key.Key8,"pak-shek-kok","Pak Shek Kok")},
            new[]{("ting-kok-road","TD_58919",300f),("tolo-highway","TD_61734",500),("fanling-highway","TD_59714",600),
                ("lam-kam-road","TD_58477",500),("brides-pool-road","TD_62981",1300),("hoi-ha-road","TD_62046",1700)},
            new[]{("tai-mei-tuk-sign","TaiMeiTukEast"),("science-park-sign","TaiPoSciencePark"),("fanling-sign","TaiWoNorth"),
                ("brides-pool-sign","BridesPool"),("sha-tin-sign","FanlingSouth")},
            null,
            new (string,Vector3,Vector3)[]{
                ("town-centre",new(560,260,-16700),new(-250,10,-17450)),
                ("lam-tsuen-river",new(700,120,-17250),new(-150,0,-17480)),
                ("industrial-estate",new(2500,260,-17500),new(1450,0,-18200)),
                ("tolo-interchange",new(1000,230,-16150),new(250,5,-16850)),
                ("tai-mei-tuk-village",new(6650,130,-19250),new(6050,5,-19750)),
                ("plover-cove-dam",new(6100,160,-19150),new(7300,5,-18300)),
                ("plover-cove-reservoir",new(5700,420,-20100),new(9000,0,-18900)),
                ("brides-pool",new(7100,170,-20900),new(7400,20,-21500)),
                ("lam-tsuen-valley",new(-3000,330,-17100),new(-4200,60,-16600)),
                ("fanling-highway-north",new(-1500,300,-20900),new(-2400,20,-21400)),
                ("pak-shek-kok-waterfront",new(4250,170,-15450),new(3500,5,-14900)),
                ("hoi-ha",new(15900,200,-18500),new(15300,5,-17850))}),
        ["--tuen-mun-review"]=new("tuen-mun",
            new[]{(Alt|Key.Key9,"tuen-mun","Tuen Mun"),(Alt|Key.Key0,"lam-tei","Lam Tei"),
                (Alt|Key.Minus,"ferry-pier","Tuen Mun Ferry Pier"),(Alt|Key.Equal,"chek-lap-kok","Chek Lap Kok Link")},
            new[]{("tuen-mun-road","TD_279250",250f),("castle-peak-road","TD_94669",140),("tsing-wun-road","TD_96991",150),
                ("kong-sham-highway","TD_118642",300),("lung-fu-road","TD_96644",400),("lung-kwu-tan-road","TD_94340",700),
                ("nim-wan-road","TD_96128",900),("undersea-tunnel","TD_267200",2600),("crossing-island","TD_267286",60)},
            new[]{("tuen-mun-sign","TuenMunWest"),("tunnel-sign","TunnelSouth"),("lam-tei-sign","LamTeiSouth"),
                ("lung-kwu-tan-sign","LungKwuTanNorth")},
            ("undersea-tunnel","TD_267170",new[]{"TD_267200","TD_267284"}),
            new (string,Vector3,Vector3)[]{
                ("town-centre",new(-20900,260,-9700),new(-20350,0,-11000)),
                ("river-mouth",new(-20700,160,-9000),new(-20600,0,-10200)),
                ("castle-peak-bay",new(-19800,220,-8300),new(-19200,0,-9100)),
                ("former-edge-at-siu-lam",new(-16000,240,-6700),new(-16500,10,-7800)),
                ("ferry-pier-overview",new(-20700,170,-8100),new(-21200,0,-8800)),
                ("tunnel-north-portal",new(-22450,90,-8250),new(-22700,0,-8500)),
                ("tunnel-south-portal",new(-21500,110,-2200),new(-21780,0,-2600)),
                ("crossing-island-overview",new(-21300,300,-1500),new(-21900,0,-2400)),
                ("castle-peak",new(-21000,420,-9200),new(-23200,350,-10600)),
                ("lung-kwu-tan",new(-26500,160,-10900),new(-25800,0,-10400)),
                ("nim-wan",new(-26000,220,-13500),new(-25500,20,-12900)),
                ("lam-tei-overview",new(-19200,260,-13000),new(-19700,0,-13700)),
                ("kong-sham-viaduct",new(-18900,160,-15000),new(-19450,15,-15300)),
                ("hung-shui-kiu",new(-18400,260,-15300),new(-18100,0,-16000))}),
        ["--tsuen-wan-district-review"]=new("tsuen-wan-district",
            new[]{(IslandKeys|Key.Key7,"route-twisk","Route Twisk"),(IslandKeys|Key.Key8,"tai-lam-tunnel","Tai Lam Tunnel"),
                (IslandKeys|Key.Key9,"tsing-lung-tau","Tsing Lung Tau"),(IslandKeys|Key.Key0,"sunny-bay","Sunny Bay")},
            new[]{("twisk-road","TD_92930",1200f),("tsing-ma-deck","TD_8466",320),("kap-shui-mun-deck","TD_8475",90),
                ("ting-kau-deck","TD_96604",60),("tuen-mun-road","TD_279257",300),("castle-peak-road","TD_110608",200),
                ("cheung-pei-shan-road","TD_111732",300),("texaco-road-flyover","TD_58546",40),("ma-wan-road","TD_9476",120)},
            new[]{("twisk-sign","RouteTwiskNorth"),("tai-lam-sign","TaiLamNorth"),("lantau-link-sign","LantauLinkEast"),
                ("sunny-bay-sign","SunnyBayExit")},
            ("tai-lam","TD_108996",new[]{"TD_93492"}),
            new (string,Vector3,Vector3)[]{
                ("tsing-ma-bridge",new(-9050,130,-6050),new(-9900,70,-6330)),
                ("kap-shui-mun-bridge",new(-11900,60,-4950),new(-12030,60,-5470)),
                ("ting-kau-bridge",new(-8900,90,-7900),new(-9520,75,-7680)),
                ("route-twisk-bends",new(-5500,300,-13850),new(-5660,180,-14110)),
                ("route-twisk-summit",new(-6600,420,-11900),new(-6200,250,-11400)),
                ("shek-wai-kok-underpass",new(-4740,46,-9170),new(-4798,-3,-9236)),
                ("town-centre",new(-5200,260,-9600),new(-4700,0,-8300)),
                ("rambler-channel",new(-4300,180,-4300),new(-5600,0,-6300)),
                ("tsing-tsuen-bridge",new(-6150,90,-6800),new(-6380,15,-7240)),
                ("ma-wan",new(-11900,190,-6700),new(-11300,0,-6000)),
                ("tsing-lung-tau-coast",new(-13300,140,-7000),new(-13300,10,-7600)),
                ("tai-lam-chung-reservoir",new(-14150,260,-8950),new(-14700,40,-9950)),
                ("sunny-bay-coast",new(-14300,200,-3700),new(-15100,0,-4700))})
    };

    private async void CaptureDistrict()
    {
        try
        {
            var review=DistrictReviews[OS.GetCmdlineUserArgs().First(DistrictReviews.ContainsKey)];
            if(DisplayServer.GetName()=="headless")throw new Exception("District captures require a rendered viewport");
            string folder=ProjectSettings.GlobalizePath("res://evidence/"+review.Folder);
            System.IO.Directory.CreateDirectory(folder);
            int count=0;
            void Press(Key key,bool shift=false)
            {
                using var e=Pressing(key,shift);
                _UnhandledInput(e);
            }
            async Task Save(string name,bool showNotice=false)
            {
                if(!showNotice)NoticeTime=0;
                if(Bus!=null)Bus.SetPaused(true);
                for(int frame=0;frame<2;frame++)
                {
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                    Hud.QueueRedraw();
                    RenderingServer.ForceDraw(false);
                }
                using var image=GetViewport().GetTexture().GetImage();
                if(image.IsEmpty() || image.SavePng($"{folder}/{name}.png")!=Error.Ok)throw new Exception("Capture failed "+name);
                GD.Print("ANTILA_DISTRICT_VIEW: "+name);
                count++;
            }
            SelfTest=true;
            ShowScreen(AppScreen.Routes);
            await Save("drive-select");
            ShowScreen(AppScreen.FreeDrive);
            foreach(var (_,file,place) in review.Starts)
            {
                if(place=="")continue;
                for(int i=0;i<FreeDrivePlaces.Count && FreeDrivePlaces[FreeDrivePlace]!=place;i++)Press(Key.Right);
                if(Screen!=AppScreen.FreeDrive || FreeDrivePlaces[FreeDrivePlace]!=place || Bus!=null)
                    throw new Exception("Expected a cold start at "+place);
                await Save(file+"-picker");
            }
            Press(review.Starts[0].Key);
            while(IsLoading)await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
            if(Bus==null || !HarbourDrive)throw new Exception("District drive did not load");
            SetProcess(false);SetPhysicsProcess(false);
            UpdateCamera(1,true);
            await Save(review.Starts[0].File+"-launch",showNotice:true);
            await Save(review.Starts[0].File+"-cab");
            Press(Key.M);await Save("local-map");
            Press(Key.Enter);await Save("circuit");
            Press(Key.M);Press(Key.M,true);await Save("overview");Press(Key.M);
            Camera.Far=5100;
            foreach(var (key,name,_) in review.Starts)
            {
                ShowScreen(AppScreen.FreeDrive);Press(key);Bus.SetPaused(true);
                if(key==Key.F2)
                {
                    SetCab(true);UpdateCamera(1,true);await Save("hang-hau-cab");
                }
                SetCab(false);
                UpdateCamera(1,true);UpdateKowloonAreaCameraFog();
                await Save(name);
                if(key!=review.Starts[0].Key)
                {
                    Press(Key.M);Press(Key.Enter);await Save(key==Key.F9?"district-loop":name+"-guide");Press(Key.M);
                }
            }
            Hud.Visible=false;
            Camera.Fov=60;
            foreach(var (name,id,station) in review.Streets)
            {
                var road=HarbourRoads[_harbourRoadIndex[id]];
                var at=GradeReviewPoint(road.Points,station);
                var forward=(GradeReviewPoint(road.Points,station+1)-at).Normalized();
                var pose=Basis.LookingAt(forward,Vector3.Up);
                var lane=at-pose.X*BusLaneCenterOffset(road.Width,road.Elevated);
                PrepareWorldAt(lane);
                Bus.GlobalTransform=new(pose,lane+Vector3.Up*.045f);
                bool narrow=road.Width<HillLaneWidth;
                Camera.Position=lane+pose*(narrow?new Vector3(2,3.4f,-15):new Vector3(9,5,-16));
                Camera.LookAt(lane+pose*new Vector3(narrow?0:-2,2,0));UpdateKowloonAreaCameraFog();
                await Save(name);
                if(name=="stone-nullah-lane")
                {
                    _freeDriveGuide=null;
                    Hud.Visible=true;SetCab(true);
                    await Save("stone-nullah-cab");
                    Press(Key.M);await Save("wan-chai-map");Press(Key.M);
                    SetCab(false);Hud.Visible=false;Camera.Fov=60;
                }
            }
            Bus.Model.Visible=false;
            // Read the bilingual boards from a bus lane, including any intervening streetlights or trees.
            foreach(var (name,node) in review.Signs)
            {
                var sign=GetNode<Node3D>("KowloonAreaWayfinding/"+node).GlobalTransform;
                var eye=sign*new Vector3(5.7f,2.3f,23);
                PrepareWorldAt(eye);
                Camera.Position=eye;Camera.LookAt(sign*new Vector3(5.7f,2.1f,-3));UpdateKowloonAreaCameraFog();
                await Save(name);
            }
            var views=review.Views.ToList();
            if(review.Tunnel is var (tunnel,ahead,lining))
            {
                var bore=SourcePath(lining);var approach=SourcePath(ahead);
                var outside=GradeReviewPoint(approach,approach.Zip(approach.Skip(1),(a,b)=>a.DistanceTo(b)).Sum()-24);
                views.Add((tunnel+"-entrance",outside+Vector3.Up*2.5f,bore[2]+Vector3.Up*3.3f));
                views.Add((tunnel+"-interior",GradeReviewPoint(bore,84)+Vector3.Up*2.5f,GradeReviewPoint(bore,118)+Vector3.Up*2.4f));
            }
            foreach(var (name,eye,aim) in views)
            {
                PrepareWorldAt(eye);
                Camera.Position=eye;Camera.LookAt(aim);UpdateKowloonAreaCameraFog();
                await Save(name);
            }
            GD.Print($"ANTILA_DISTRICT_CAPTURE_OK: {count} rendered views");
            QuitGame();
        }
        catch(Exception error){GD.PushError("ANTILA_DISTRICT_CAPTURE_FAILED: "+error);QuitGame(1);}
    }
}
