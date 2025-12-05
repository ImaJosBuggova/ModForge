using System.Collections.Generic;
using Microsoft.Xna.Framework;
using ModForge.Client.BaseTypes;

namespace ModForge.Client.Scenes;

public class Scene(ModForge modForge) : DrawableGameComponent(modForge)
{
    List<GameComponent> components = [];

    List<Object2D> objects2D = [];

    public override void Initialize()
    {
        base.Initialize();
    }

    protected override void LoadContent()
    {
        base.LoadContent();
    }

    public override void Update(GameTime gameTime)
    {
        components.ForEach(x => x.Update(gameTime));
        objects2D.ForEach(x => x.Update(gameTime));
        base.Update(gameTime);
    }

    public override void Draw(GameTime gameTime)
    {
        components.ForEach(x => {
            if (x is DrawableGameComponent drawable) drawable.Draw(gameTime);
        });
        
        objects2D.ForEach(x => x.Draw(gameTime));
        base.Draw(gameTime);
    }

    protected override void UnloadContent()
    {
        base.UnloadContent();
    }

    public void AddObject2D(Object2D obj)
    {
        obj.Initialize();
        objects2D.Add(obj);
    }
}