using Godot;
using System.Linq;

public partial class Main
{
    // The pick lasts for the session, across the scene reload that restarts a service. Services are
    // always driven in the bus; free drive and every guided drive use the pick.
    private static int _vehiclePick;
    internal static readonly VehicleProfile[] FreeDriveVehicles=VehicleProfile.All.Where(v=>v.Modes.HasFlag(DriveModes.FreeDrive)).ToArray();
    internal VehicleProfile Vehicle=>FreeDriveVehicles[_vehiclePick];

    // The free drive card's vehicle row. From other cards [ and ] keep starting the Beacon Hill drives.
    private bool VehicleMenuInput(InputEvent e)
    {
        if(e is InputEventMouseButton {Pressed:true,ButtonIndex:MouseButton.Left} click)
        {
            var at=Hud.Virtual(click.Position);
            for(int i=0;i<FreeDriveVehicles.Length;i++)
                if(Hud.VehicleChip(i).HasPoint(at)){_vehiclePick=i;return true;}
        }
        if(e is not InputEventKey {Pressed:true,Echo:false} key)return false;
        var code=key.PhysicalKeycode==Key.None?key.Keycode:key.PhysicalKeycode;
        if(code is not (Key.Bracketleft or Key.Bracketright))return false;
        _vehiclePick=Mathf.PosMod(_vehiclePick+(code==Key.Bracketright?1:-1),FreeDriveVehicles.Length);
        return true;
    }
}
