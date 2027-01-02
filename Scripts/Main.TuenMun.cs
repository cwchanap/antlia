using Godot;
using System;
using System.Linq;

public partial class Main
{
    // Tuen Mun District with the undersea tunnel to the boundary crossing island, and the first places to turn round in
    // Yuen Long. All of it lies on the hill terrain. See docs/TUEN_MUN.md.
    private const string TuenMun="tuen-mun";

    private void CheckTuenMun()
    {
        CheckDistrictSize(TuenMun,2287,190);
        // The land runs on over the former western and northern edges of the drawn terrain.
        CheckFormerEdge(new(32,0),new(-20288,-12864),new(-20288,-14464),new(-20288,-256));
        CheckFormerEdge(new(0,32),new(-19968,-14592),new(-18304,-14592),new(-17408,-14592),new(-16128,-14592));
        // The Tuen Mun River from Castle Peak Bay up to San Hui, the strait over the tunnel, and off Lung Kwu Tan and Siu Lam.
        CheckWaterAt("WesternWater",new(-20426,-8800),new(-20699,-10407),new(-20610,-10800),new(-20525,-11173),new(-20400,-11602),
            new(-20188,-11990),new(-22609,-7500),new(-21664,-5502),new(-26800,-10000),new(-17000,-7000));
        using(var survey=new RoadSurvey(this))
            CheckDistrictRoads(TuenMun,new[]{(DistrictEnds(TsuenWanHills),30)},250339);
        // Both tubes dive below the strait, lined from shore to shore, with the sea closed over them.
        foreach(string id in new[]{"TD_267200","TD_267008"})
        {
            int index=_harbourRoadIndex[id];
            if(!_districtBores.TryGetValue(index,out var bore) || bore.Last-bore.First<1280 || HarbourRoads[index].Points.Min(p=>p.Y)>-34)
                throw new Exception($"Incomplete undersea tunnel on {id}");
        }
        foreach(string id in TunnelNames.Keys)
            if(FindChild($"ShaTinPortal_{id}_Entry",true,false)==null)throw new Exception($"No tunnel entrance shows the name of {id}");
        CheckSignedCabPostings(new (string,float,int)[]{
            ("TD_165373",100,80),("TD_165373",330,50),("TD_165373",600,80),("TD_279251",160,80),("TD_260219",100,70),
            ("TD_260219",450,50),("TD_260219",680,80),("TD_97262",300,80),("TD_118642",400,80),("TD_111767",100,50),("TD_111767",300,80),
            ("TD_276986",150,70),("TD_276986",400,50),("TD_94775",80,50),("TD_94775",800,70),("-TD_94775",400,70),
            ("TD_94340",500,50),("-TD_94340",500,50),("TD_96128",900,50),("TD_95284",200,70),("TD_94669",140,50),
            ("TD_267200",2600,80),("TD_267008",2600,80),("TD_267188",240,50),("TD_96991",150,50)},true);
        Hud.CheckExpandedMapFooter();
        GD.Print("ANTILA_TUEN_MUN_OK: joins, road support, former edge, river and sea, undersea tunnel, street names and 50/70/80 km/h postings");
    }

    // Scripted drives over the trunk roads, town streets and villages that the guided drives miss.
    private static readonly (string Circuit,string Name,int[] Roads)[] TuenMunDrives={
        ("tuen-mun-road","Siu Lam to Yuen Long on Tuen Mun Road",new[]{
            279260,165373,96624,95299,96943,97120,96555,279253,279254,97121,96633,97117,96635,279249,279250,95350,96658,95333,
            96982,97002,94204,96994,97088,97089,121514,97032,96968,97026,96949,96722,96950,97263,110551,96730,279711,
            97261,96558,95310,96560,97096,96561,95308}),
        ("tuen-mun-road","Yuen Long to Siu Lam on Tuen Mun Road",new[]{
            95309,96562,97097,110531,96559,97098,96557,279710,97260,96729,97262,95293,96721,96948,97045,96967,97031,
            96995,96965,111862,97304,96657,260221,260220,95349,279248,279247,96634,97116,96632,279252,97118,279251,
            96957,97119,94706,96626,95356}),
        ("kong-sham","Tuen Mun Road to Ha Tsuen",new[]{
            96950,97263,110549,118642,111684,279808,279807,279806,279805,111768}),
        ("kong-sham","Ha Tsuen to Tuen Mun Road",new[]{
            111767,279794,111685,279793,279792,279791,279790,296425,110548,163838,95293,96721}),
        ("kong-sham","Ha Tsuen to Yuen Long Highway",new[]{
            111767,279794,111685,279793,279792,279791,279790,110851,96560,97096,96561,95308}),
        ("kong-sham","Yuen Long Highway to Ha Tsuen",new[]{
            95309,96562,97097,110839,110852,118642,111684,279808,279807,279806,279805,111768}),
        ("lung-fu-road","Lung Fu Road westbound",new[]{96644,97110,276994,276986,267166,267167,267168,94390}),
        ("lung-fu-road","Lung Fu Road eastbound",new[]{276983,276990,95341,96645}),
        ("town","Tsing Wun Road northbound",new[]{96991,97034,98707,-95165,94116,97050}),
        ("town","Tsing Wun Road southbound",new[]{97081}),
        ("town","Wong Chu Road eastbound",new[]{96653}),
        ("town","Wong Chu Road westbound",new[]{96652}),
        ("town","Town streets from Tsing Tin Road",new[]{
            97030,94573,-94396,94798,97051,-95218,94788,94789,94790,94791,94792,-93941,268788,268789,-268775,-268773,
            268770,-268765,-268764,-268763,-268761,-268757,-268754,-268753,-263831,-268803,-263829,263827,263838,
            263844}),
        ("town","Tsing Lun Road to Tsing Tin Interchange",new[]{
            263833,93963,94418,94417,94562,94563,94402,94406,94388,95313,96727,97101,94148,94147,94149,96971,
            94636,97045,95295,96709}),
        ("town","Town streets to Tsing Tin Road",new[]{
            96711,97102,97031,96952,96674,96666,96672,96662,-96670,-96669,96678,95325,93887,-94916,94952,95182,97083,
            108656,94954,-94953,96677,95328,-94957,-95162,164250,94198,272563,95174,95175,94808,94806,94807,97053,94804,
            94805,97054,-94800,-94395,97052,94799,94396,94572,97027}),
        ("town","Tsing Tin Interchange",new[]{96710}),
        ("town","Ming Kum Road to Tsun Wen Road",new[]{
            97052,94799,94798,97051,-95218,94788,94789,94790,94796,94797,94235,95220,-94975,94979}),
        ("town","Hoi Wong Road to Hoi Wing Road",new[]{
            94289,-94282,94292,94293,95085,95086,94178,95089,94811,94812,-94874,94829,97055}),
        ("so-kwun-wat","So Kwun Wat Road",new[]{
            94934,94922,-94919,94926,-94925,-94674,284622,284623,284624,284625,94674,94925,94933,94919,-94922,94921,
            -94918,-94715,95075,97229,96636,96059,94716,94728,96435,165025,96439,96441,267823,261682}),
        ("so-kwun-wat","So Kwun Wat Road southbound",new[]{94921}),
        ("nim-wan","Nim Wan Road to Lung Kwu Tan",new[]{96128,96127,260496,94590,94338}),
        ("nim-wan","Lung Kwu Tan to Nim Wan",new[]{
            -94340,-94339,-272624,-94338,-94590,-260496,-96127,-96128}),
        ("villages","Shun Tat Street",new[]{96308}),
        ("villages","Fuk Hang Tsuen Road",new[]{-164954}),
        ("villages","Tsing Chung Koon Road",new[]{97264}),
        ("villages","Yeung Tsing Road",new[]{93916,260577,93932,94048,-97000}),
        ("villages","Ng Lau Road",new[]{93882,-96323,-94415,-94079,94511,94667,93996}),
        ("villages","Tsing Lun Road",new[]{
            93991,94972,94974,94975,94260,94187,94186,-94188,94190,269765,94609,-94264,269768,269769,269770,-269768,
            94264})
    };
}
