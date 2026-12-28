using UnityEngine;

namespace RageRoom
{
    /// <summary>
    /// Reset room (Part 3a): every breakable whole and back where it started, the cloths hung again, the debris swept up,
    /// what you threw back in your pouch, what you hold put down, the loose paper picked up, the chopped logs whole, and the damage bill at zero. It only walks lists the
    /// pieces register themselves in, so it never searches the scene, and it reuses everything that already exists:
    /// nothing is created.
    /// </summary>
    public static class RoomReset
    {
        public static void Run()
        {
            for (int i = 0; i < Grabber.s_enabled.Count; i++)
                if (Grabber.s_enabled[i] != null && Grabber.s_enabled[i].Held != null) Grabber.s_enabled[i].Drop();
            for (int i = 0; i < ThrowablePool.s_enabled.Count; i++) ThrowablePool.s_enabled[i].ReturnAll();
            DebrisManager debris = DebrisManager.Instance;
            if (debris != null) debris.ClearAll();
            for (int i = 0; i < Breakable.s_all.Count; i++)
                if (Breakable.s_all[i] != null) Breakable.s_all[i].ResetToStart();
            for (int i = 0; i < ReturnsOnReset.s_all.Count; i++) ReturnsOnReset.s_all[i].ResetToStart(); // after what they lie on
            for (int i = 0; i < SoftSurface.s_riding.Count; i++) SoftSurface.s_riding[i].Refix(); // after their frames
            for (int i = 0; i < VehicleSag.s_all.Count; i++)
                if (VehicleSag.s_all[i] != null) VehicleSag.s_all[i].ResetToStart(); // after the breakables: whole, then pumped up
            for (int i = 0; i < HangingRope.s_all.Count; i++) HangingRope.s_all[i].Rehang(); // then the cloths, ropes among them
            ClothWorld cloth = ClothWorld.Existing;
            if (cloth != null) cloth.ResetAll();
            WoodDebris chips = WoodDebris.Existing;
            if (chips != null) chips.ClearAll();
            for (int i = 0; i < WoodLog.s_all.Count; i++) WoodLog.s_all[i].ResetToStart();
            if (PaperSheets.Current != null) PaperSheets.Current.ClearAll();
            WetPatches.Clear();
            StackHold.HoldAllAgain();
            Physics.SyncTransforms(); // moves first, then sleep: a move left pending would wake them again
            RealWorldPhysics world = RealWorldPhysics.Instance;
            if (world != null) world.SleepAsOnLoad();
            BillTracker.RequestReset();
            if (PlayerController.Current != null) PlayerController.Current.ReturnToStart();
        }
    }
}
