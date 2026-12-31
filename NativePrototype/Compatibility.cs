global using Pose = MapBuilder.StationPose;
global using InvalidDataException = System.IO.IOException;

using UnityEngine;

namespace MapBuilder
{
    // The stock player omits UnityEngine.Pose. StationFile encodes position and rotation directly.
    internal readonly record struct StationPose(Vector3 position, Quaternion rotation)
    {
        internal static StationPose identity => new(Vector3.zero, Quaternion.identity);
        internal Vector3 forward => rotation * Vector3.forward;
        internal Vector3 up => rotation * Vector3.up;
    }
}

namespace System.Runtime.CompilerServices
{
    internal sealed class IsExternalInit { }
}
