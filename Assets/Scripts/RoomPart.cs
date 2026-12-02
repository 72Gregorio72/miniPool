using UnityEngine;

/// <summary>A painted piece of the room (LevelBuilder.Room): `role` names its color in the world's RoomLook
/// (planks0, rug, wallpaper1, panel, paint2.0...), so the hand-placed menu room takes any world's colors (LevelBuilder.PaintRoom).</summary>
public class RoomPart : MonoBehaviour
{
    public string role;
}
