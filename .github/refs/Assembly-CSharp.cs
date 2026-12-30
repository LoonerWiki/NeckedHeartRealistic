// Compile-only game API. Never install this assembly.
using UnityEngine;
[assembly: System.Runtime.CompilerServices.ReferenceAssembly]

public class BalloonSimulator : MonoBehaviour {}
public static class BalloonImagePrints {}
public class BalloonBodyPhysics : MonoBehaviour
{
    public BalloonDefinition Definition { get; }
}
public class BalloonDefinition : ScriptableObject
{
    public string displayName;
    public bool allowColorChange, heart;
    public float startStrokes, maximumVolume, maximumPumpVolumePerStroke;
    public bool HasCharacter { get; }
}
