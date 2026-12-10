using Silk.NET.Maths;

namespace FfxivVR;

public class HeadReference
{
    public Vector2D<float>? Origin { get; private set; }

    public void Update(Vector3D<float> position, bool recalibrate)
    {
        if (recalibrate || Origin == null)
        {
            Origin = new Vector2D<float>(position.X, position.Z);
        }
    }

    public void Reset() => Origin = null;
}