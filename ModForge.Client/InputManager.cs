using Microsoft.Xna.Framework;

namespace ModForge.Client;

public class InputManager(ModForge modForge) : GameComponent(modForge)
{
    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
    }
}

public enum InputType { KeyboardMouse, Controller }