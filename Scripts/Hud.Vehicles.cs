using Godot;

public partial class Hud
{
    internal Rect2 VehicleChip(int i)=>new(58+i*188,104,184,148);
    private static string VehicleLabel(VehicleProfile vehicle)=>vehicle==VehicleProfile.Car?"Car":vehicle.Name;

    // Each vehicle's drawing over its name and top speed; an ink frame marks the chosen one.
    private void DrawVehiclePicker()
    {
        for(int i=0;i<Main.FreeDriveVehicles.Length;i++)
        {
            var vehicle=Main.FreeDriveVehicles[i];var r=VehicleChip(i);
            bool selected=vehicle==Main.Vehicle;
            if(selected || Hot(r))DrawStyleBox(UiKit.Box(Hot(r) && !selected?UiKit.Pale:Colors.White,22,selected?UiKit.Ink:null,7),r);
            this.VehicleArt(Kit,vehicle,new(r.Position.X+22,r.Position.Y+8,140,102));
            string name=VehicleLabel(vehicle),speed=$" {vehicle.TopKmh:0}";
            float left=r.GetCenter().X-(Kit.Bold.Width(name,19)+TextWidth(speed,19))/2;
            Bold(name,left,r.Position.Y+134,19,selected?UiKit.Ink:UiKit.Muted);
            Text(speed,left+Kit.Bold.Width(name,19),r.Position.Y+134,19,UiKit.Muted);
        }
    }
}
