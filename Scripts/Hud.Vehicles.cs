using Godot;
using System.Linq;

public partial class Hud
{
    internal Rect2 VehicleChip(int i)=>new(60+i*183,112,170,100);
    private static string VehicleLabel(VehicleProfile vehicle)=>vehicle==VehicleProfile.Car?"Car":vehicle.Name;

    private void DrawVehiclePicker()
    {
        for(int i=0;i<Main.FreeDriveVehicles.Length;i++)
        {
            var vehicle=Main.FreeDriveVehicles[i];var r=VehicleChip(i);
            bool selected=vehicle==Main.Vehicle;
            Card(r,selected);
            DrawVehicleIcon(this,vehicle,r.Position+new Vector2(37,20),1.5f);
            string name=VehicleLabel(vehicle),speed=$" {vehicle.TopKmh:0}";
            float left=r.GetCenter().X-(TextWidth(name,15)+TextWidth(speed,12))/2;
            Text(name,left,r.Position.Y+80,15);
            Text(speed,left+TextWidth(name,15),r.Position.Y+80,12,_muted);
        }
    }

    // The vehicles on short stretches of road, standing in for key art on the lobby's free drive card.
    internal void DrawVehicleArt(CanvasItem canvas,Vector2 size)
    {
        canvas.DrawRect(new(Vector2.Zero,size),new Color("0b181a"));
        const float scale=3.2f;
        for(int i=0;i<Main.FreeDriveVehicles.Length;i++)
        {
            var at=new Vector2(i%2*size.X/2+(size.X/2-64*scale)/2,i/2*size.Y/2+size.Y/4-14*scale);
            float road=at.Y+23*scale;
            canvas.DrawRect(new(at.X-14,road,64*scale+28,3),UiKit.Edge);
            for(float x=at.X;x<at.X+64*scale;x+=34)canvas.DrawRect(new(x,road+10,18,3),new Color(UiKit.Edge,.6f));
            DrawVehicleIcon(canvas,Main.FreeDriveVehicles[i],at,scale);
        }
    }

    // A small side view, drawn facing left in a 64 x 24 box.
    private void DrawVehicleIcon(CanvasItem canvas,VehicleProfile vehicle,Vector2 at,float scale)
    {
        void Outline(string colour,params float[] xy)=>canvas.DrawColoredPolygon(
            Enumerable.Range(0,xy.Length/2).Select(i=>at+new Vector2(xy[i*2],xy[i*2+1])*scale).ToArray(),new Color(colour));
        void Slab(float x,float y,float w,float h,string colour)=>canvas.DrawRect(new(at+new Vector2(x,y)*scale,new Vector2(w,h)*scale),new Color(colour));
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
            canvas.DrawCircle(wheel,4*scale,new Color("0a1c1c"),true,-1,true);
            canvas.DrawArc(wheel,4*scale,0,Mathf.Tau,24,new Color("e9eee4"),1.3f,true);
        }
    }
}
