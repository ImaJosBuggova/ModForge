using Microsoft.Xna.Framework;

namespace ModForge.Client;

public class InputManager(Game game) : GameComponent(game)
{
    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
    }
}

public enum InputType { KeyboardMouse, Controller }