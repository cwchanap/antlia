using Godot;

// The free drive screen: the vehicles, the starting points as stations, a map of the chosen one and Drive.
public partial class Hud
{
    public static readonly Rect2 FreeStartButton=new(850,744,530,108);
    private static readonly Rect2 FreeCardArea=new(850,112,530,560),FreeMapArea=new(862,124,506,536);
    private const float GuidedHintY=846;
    private const string GuidedHint="Guided drive keys: Shift + M while driving";
    // Four places to a line; a station sits 24 below the button's top, its name under it.
    internal Rect2 PlaceButton(int i)=>new(12+i%4*196,278+i/4*60,196,60);

    private void DrawFreeDrive()
    {
        DrawPaper();
        DrawHeader("Free drive");
        DrawVehiclePicker();
        DrawPlaces(Game.FreeDrivePlace);
        DrawPlaceMap(Game.FreeDrivePose);
        float end=1380;
        if(Game.FreeDriveCircuitKey is {} key)
        {
            string circuit=(key is >=Key.F1 and <=Key.F9?$"{key} or Shift+{1+(key-Key.F1)}":Main.KeyName(key))+" circuit";
            end-=Kit.Bold.Width(circuit,18);
            Bold(circuit,end,718,18,UiKit.Muted);
            end-=16;
        }
        TextFit(Game.FreeDrivePlaces[Game.FreeDrivePlace],850,720,end-850,30);
        this.Go(Kit,FreeStartButton.Position.X,FreeStartButton.End.X,806,UiKit.Blue,"play","Drive","Enter",Hot(FreeStartButton));
        this.Symbol(Kit,"keyboard",new(68,GuidedHintY-5),17,UiKit.Muted);
        Text(GuidedHint,86,GuidedHintY,15,UiKit.Muted);
    }

    // The starting points as stations on lines, the chosen one larger with a pin.
    private void DrawPlaces(int chosen)
    {
        var lines=new[]{UiKit.Blue,UiKit.Green,UiKit.Purple,UiKit.Orange,UiKit.Red,UiKit.Teal,new Color("4658a9"),new Color("d6408f"),new Color("8a5a2b")};
        int count=Game.FreeDrivePlaces.Count;
        for(int row=0;row*4<count;row++)
        {
            float y=PlaceButton(row*4).Position.Y+24;
            this.Line(lines[row%lines.Length],14,new(110,y),new(PlaceButton(System.Math.Min(row*4+3,count-1)).GetCenter().X,y));
        }
        for(int i=0;i<count;i++)
        {
            var r=PlaceButton(i);
            bool selected=i==chosen;
            var at=new Vector2(r.GetCenter().X,r.Position.Y+24);
            this.StationButton(at,selected?18:13,UiKit.Ink,selected?7:6,Hot(r));
            if(selected)this.Symbol(Kit,"map-pin",at,24,UiKit.Ink);
            BoldCentered(Game.FreeDrivePlaces[i],at.X,at.Y+(selected?36:33),19,selected?UiKit.Ink:UiKit.Muted);
        }
    }

    private void DrawPlaceMap((Vector3 Position,float Heading) pose)
    {
        DrawStyleBox(UiKit.Box(Colors.White,20,UiKit.Hairline),FreeCardArea);
        DrawGpsSurface(new(FreeMapArea,Flat(pose.Position),1.1f,0,FreeMapArea.GetCenter()),pose.Position,pose.Heading,true);
    }
}
