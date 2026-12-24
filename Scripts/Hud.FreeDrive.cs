using Godot;

// The free drive screen: vehicle tiles, the starting points, a map of the chosen one and Drive.
public partial class Hud
{
    public static readonly Rect2 FreeStartButton=new(820,752,560,70);
    private static readonly Rect2 FreeCardArea=new(820,112,560,622),FreeMapArea=new(840,182,520,540);
    private const float GuidedHintY=804;
    private const string GuidedHint="Guided drives keep their keys; the full list stays on the in-game map (Shift + M)";
    internal Rect2 PlaceButton(int i)=>new(60+i%4*185,232+i/4*100,177,92);

    private void DrawFreeDrive()
    {
        DrawBackdrop();
        DrawHeader("Free drive");
        DrawVehiclePicker();
        for(int i=0;i<Game.FreeDrivePlaces.Count;i++)
        {
            var r=PlaceButton(i);
            bool selected=i==Game.FreeDrivePlace;
            Card(r,selected);
            Symbol("map-pin",r.Position.X+14,r.Position.Y+38,15,selected?_mint:new Color("516c67"));
            Text(Game.FreeDrivePlaces[i],r.Position.X+34,r.Position.Y+51,14,selected?_mint:_paper);
        }
        var (position,heading)=Game.FreeDrivePose;
        DrawStyleBox(UiKit.Box(_panel),FreeCardArea);
        Symbol("map-pin",840,136,22,UiKit.Gold);
        Text(Game.FreeDrivePlaces[Game.FreeDrivePlace],872,156,26);
        if(Game.FreeDriveCircuitKey is {} key)
            TextRight($"{key} or Shift+{1+(key-Key.F1)}   guided circuit",1360,153,13,_mint);
        DrawGpsSurface(new(FreeMapArea,Flat(position),1.1f,0,FreeMapArea.GetCenter()),position,heading,true);
        DrawStyleBox(UiKit.Box(_mint,14),FreeStartButton);
        ActionLabel(FreeStartButton,"play","Drive","Enter");
        Symbol("keyboard",60,GuidedHintY-13,17,_muted);
        Text(GuidedHint,86,GuidedHintY,13,_muted);
    }
}
