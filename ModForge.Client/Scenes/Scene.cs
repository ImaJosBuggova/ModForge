using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace ModForge.Client.Scenes;

public abstract class Scene(ModForge modForge) : GameObject(modForge)
{
    public Camera Camera { get; private set; } = new Camera();

    public override void Initialize()
    {
        Game.Components.Add(Camera);
    }

    public override void Update(GameTime gameTime)
    {
        // var mouse = Mouse.GetState();
        // var center = new Point(
        //     GraphicsDevice.Viewport.Width / 2,
        //     GraphicsDevice.Viewport.Height / 2
        // );

        //Camera.ApplyMouseDelta(mouse.X - center.X, mouse.Y - center.Y);

        

        //Camera.Update(gameTime);
    }
}