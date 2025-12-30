using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace ModForge.Client;

public static class Utils
{
    public static Vector3 Size(this BoundingBox b)
        => b.Max - b.Min;
    
    public static bool Intersects(this Ray ray, BoundingBox box, out float distance)
    {
        float? d = ray.Intersects(box);
        if (d.HasValue)
        {
            distance = d.Value;
            return true;
        }

        distance = float.MaxValue;
        return false;
    }

    public static Texture2D BlankTexture(GraphicsDevice graphicsDevice)
    {
        if(_blankTexture == null)
        {
            _blankTexture = new Texture2D(graphicsDevice, 1, 1);
            _blankTexture.SetData([Color.White]);
        }

        return _blankTexture;
    }

    static Texture2D _blankTexture;
}