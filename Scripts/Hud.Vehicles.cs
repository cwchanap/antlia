using Godot;
using System.Linq;

public partial class Hud
{
    internal Rect2 VehicleChip(int i)=>new(640+i*182,496,172,62);

    private void DrawVehiclePicker()
    {
        Text("VEHICLE",640,487,13,_mint);
        Text("[  /  ]  Change",1240,487,13,_muted);
        for(int i=0;i<Main.FreeDriveVehicles.Length;i++)
        {
            var vehicle=Main.FreeDriveVehicles[i];var r=VehicleChip(i);
            bool selected=vehicle==Main.Vehicle;
            Card(r,selected,selected?null:new Color(.07f,.15f,.15f,.9f));
            DrawVehicleIcon(vehicle,r.Position+new Vector2(10,10));
            Text(vehicle.Name,r.Position.X+78,r.Position.Y+22,15,selected?_mint:_paper);
            Text($"Top {vehicle.TopKmh:0} km/h",r.Position.X+78,r.Position.Y+43,11,_mint);
        }
    }

    // A small side view, drawn facing left in a 64 x 24 box.
    private void DrawVehicleIcon(VehicleProfile vehicle,Vector2 at)
    {
        const float scale=.92f;
        void Outline(string colour,params float[] xy)=>DrawColoredPolygon(
            Enumerable.Range(0,xy.Length/2).Select(i=>at+new Vector2(xy[i*2],xy[i*2+1])*scale).ToArray(),new Color(colour));
        void Slab(float x,float y,float w,float h,string colour)=>DrawRect(new(at+new Vector2(x,y)*scale,new Vector2(w,h)*scale),new Color(colour));
        float front=17,rear=47;
        if(vehicle==VehicleProfile.Bus){Slab(2,3,58,15,"edaa47");Slab(6,6,44,5,"142626");front=14;rear=48;}
        else if(vehicle==VehicleProfile.Minibus)
        {
            Outline("e9eee4",6,18, 6,8, 8,5.5f, 10.5f,4.3f, 14,4, 50,4, 54,4.8f, 56.5f,6.8f, 58,10, 58,18);
            Slab(6,12,52,3,"2f9e6a");Slab(16,6,34,4,"142626");front=16;rear=48;
        }
        else if(vehicle==VehicleProfile.Taxi)
        {
            Outline("c8312c",6,18, 6,13, 14,12, 20,6, 40,6, 48,12, 58,13, 58,18);
            Slab(26,3,8,3,"ffd084");Slab(22,8,16,4,"142626");
        }
        else
        {
            Outline("7d8fa6",5,18, 5,13, 15,11, 22,6, 40,6, 49,11, 59,13, 59,18);
            Slab(23,8,16,4,"142626");
        }
        foreach(float x in new[]{front,rear})
        {
            var wheel=at+new Vector2(x,19)*scale;
            DrawCircle(wheel,4*scale,new Color("0a1c1c"),true,-1,true);
            DrawArc(wheel,4*scale,0,Mathf.Tau,16,new Color("e9eee4"),1,true);
        }
    }
}
