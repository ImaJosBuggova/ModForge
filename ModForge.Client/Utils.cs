using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace ModForge.Client;

public static class Utils
{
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